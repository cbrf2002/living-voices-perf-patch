using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Reflection.Emit;
using System.Security.Cryptography;
using HarmonyLib;
using LivingVoices;
using Meitou.Modding;

namespace LivingVoicesPerf;

public sealed class PerformanceMod : IMod
{
    internal const string Id = "living_voices_perf";
    internal const string OriginalSha256 = "DC0ABB661600B7A0AA1BA809A365307A3ABB7D4A8DECC652E66A8CDB743B4649";

    public void Initialize(ModContext context)
    {
        var original = context.Dependency<IMod>("living_voices")?.GetType().Assembly;
        if (original is null || !MatchesOriginal(original))
        {
            context.Log("Living Voices DLL does not match the tested Workshop build. Hotfix inactive.");
            return;
        }

        string? profiling = Environment.GetEnvironmentVariable("LIVING_VOICES_PERF_PROFILE");
        ViewPatch.Install(context.Harmony, context.Log, profiling);
        context.Log(profiling == "baseline"
            ? "Profiling the original Living Voices relationship scan."
            : "Indexed Living Voices v0.10.1 inspector kinship refresh enabled.");
    }

    internal static bool MatchesOriginal(Assembly original)
    {
        if (original != typeof(KinshipGraph).Assembly || !File.Exists(original.Location)) return false;
        using var stream = File.OpenRead(original.Location);
        return Convert.ToHexString(SHA256.HashData(stream)) == OriginalSha256;
    }
}

internal static class ViewPatch
{
    private static readonly MethodInfo OriginalScan = typeof(KinshipGraph).GetMethod(nameof(KinshipGraph.AllRelativesOf))!;
    private static bool baseline;
    private static Action<string>? profileLog;
    [ThreadStatic] private static ViewTiming? currentView;

    internal static void Install(Harmony harmony, Action<string> log, string? profiling = null)
    {
        if (Harmony.GetPatchInfo(BuildView)?.Transpilers.Count > 0)
            throw new InvalidOperationException("Another mod already rewrites the Living Voices inspector refresh.");

        // Validate the private field bindings before touching the running simulation.
        _ = new RelativeCandidates(new KinshipGraph());
        baseline = profiling == "baseline";
        profileLog = profiling is "baseline" or "indexed" ? log : null;

        try
        {
            harmony.Patch(BuildView,
                prefix: profileLog is null ? null : Hook(nameof(BeginView)),
                transpiler: Hook(nameof(ReplaceScan)),
                finalizer: profileLog is null ? null : Hook(nameof(EndView)));
            if (profileLog is not null)
            {
                foreach (string name in new[] { "ScanCharacters", "StepKinshipAndSocialArcs" })
                    harmony.Patch(RequiredOriginalMethod(name), prefix: Hook(nameof(BeginMethod)), postfix: Hook(nameof(EndMethod)));
            }
        }
        catch
        {
            Uninstall(harmony);
            throw;
        }
    }

    internal static void Uninstall(Harmony harmony)
    {
        foreach (string name in new[] { "BuildView", "ScanCharacters", "StepKinshipAndSocialArcs" })
        {
            MethodInfo? method = AccessTools.DeclaredMethod(typeof(LivingVoicesSystem), name);
            if (method is not null && Harmony.GetPatchInfo(method)?.Owners.Contains(harmony.Id) == true)
                harmony.Unpatch(method, HarmonyPatchType.All, harmony.Id);
        }
        profileLog = null;
        baseline = false;
    }

    private static MethodInfo BuildView => RequiredOriginalMethod("BuildView");

    private static MethodInfo RequiredOriginalMethod(string name) => AccessTools.DeclaredMethod(typeof(LivingVoicesSystem), name)
        ?? throw new MissingMethodException(nameof(LivingVoicesSystem), name);

    private static HarmonyMethod Hook(string name) => new(AccessTools.DeclaredMethod(typeof(ViewPatch), name));

    private static IEnumerable<CodeInstruction> ReplaceScan(IEnumerable<CodeInstruction> instructions, ILGenerator generator)
    {
        var body = instructions.ToList();
        int index = body.FindIndex(instruction => instruction.Calls(OriginalScan));
        if (index < 0 || body.FindLastIndex(instruction => instruction.Calls(OriginalScan)) != index)
            throw new InvalidOperationException("Expected one AllRelativesOf call in the Living Voices inspector refresh.");

        // A local gives every refresh its own index, including nested calls and exceptions.
        LocalBuilder candidates = generator.DeclareLocal(typeof(RelativeCandidates));
        var loadAddress = new CodeInstruction(OpCodes.Ldloca, candidates);
        loadAddress.labels.AddRange(body[index].labels);
        loadAddress.blocks.AddRange(body[index].blocks);
        body[index] = new CodeInstruction(OpCodes.Call, AccessTools.DeclaredMethod(typeof(ViewPatch), nameof(Scan)));
        body.Insert(index, loadAddress);
        body.Insert(0, new CodeInstruction(OpCodes.Stloc, candidates));
        body.Insert(0, new CodeInstruction(OpCodes.Ldnull));
        return body;
    }

    private static List<(ulong TargetId, KinResolution Resolution)> Scan(KinshipGraph graph, ulong observer,
        IEnumerable<ulong> originalCandidates, ref RelativeCandidates? candidates)
    {
        if (profileLog is null)
            return (candidates ??= new RelativeCandidates(graph)).Resolve(graph, observer, out _);

        long start = Stopwatch.GetTimestamp();
        int pairs = 0;
        var result = baseline ? graph.AllRelativesOf(observer, originalCandidates)
            : (candidates ??= new RelativeCandidates(graph)).Resolve(graph, observer, out pairs);
        if (currentView is { } view)
        {
            view.RelativesTicks += Stopwatch.GetTimestamp() - start;
            view.Observers++;
            view.Pairs += pairs;
            view.Relations += result.Count;
            view.Profiles = (originalCandidates as ulong[])?.Length ?? 0;
        }
        return result;
    }

    private sealed class ViewTiming
    {
        internal readonly long Start = Stopwatch.GetTimestamp();
        internal readonly long Allocated = GC.GetAllocatedBytesForCurrentThread();
        internal long RelativesTicks;
        internal int Observers, Pairs, Relations, Profiles;
    }

    private static void BeginView(out ViewTiming? __state)
    {
        __state = currentView;
        currentView = new ViewTiming();
    }

    private static void EndView(ViewTiming? __state, Exception? __exception)
    {
        var view = currentView;
        currentView = __state;
        if (view is null || __exception is not null) return;
        string mode = baseline ? "baseline" : "indexed";
        double total = Stopwatch.GetElapsedTime(view.Start).TotalMilliseconds;
        double relatives = view.RelativesTicks * 1000.0 / Stopwatch.Frequency;
        long bytes = GC.GetAllocatedBytesForCurrentThread() - view.Allocated;
        profileLog?.Invoke(string.Create(CultureInfo.InvariantCulture,
            $"LV-PERF {mode} BuildView ms={total:F3} relativesMs={relatives:F3} bytes={bytes} profiles={view.Profiles} observers={view.Observers} indexedPairs={view.Pairs} relations={view.Relations}"));
    }

    private static void BeginMethod(out long __state) => __state = Stopwatch.GetTimestamp();

    private static void EndMethod(MethodBase __originalMethod, long __state)
    {
        double ms = Stopwatch.GetElapsedTime(__state).TotalMilliseconds;
        profileLog?.Invoke(string.Create(CultureInfo.InvariantCulture, $"LV-PERF {__originalMethod.Name} ms={ms:F3}"));
    }
}
