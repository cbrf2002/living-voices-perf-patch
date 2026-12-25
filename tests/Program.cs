using System.Diagnostics;
using System.Reflection;
using HarmonyLib;
using LivingVoices;
using LivingVoicesPerf;

const ulong HighId = 0xF000_0000_0000_0090UL;
const ulong VirtualExample = 1UL << 32;

if (!PerformanceMod.MatchesOriginal(typeof(KinshipGraph).Assembly))
    throw new InvalidOperationException("The test must use the installed Living Voices assembly.");

if (args.Length != 0)
{
    if (args.Length != 2) throw new ArgumentException("Pass the original and round-trip living_voices.dat paths.");
    SaveContinuity.Compare(args[0], args[1]);
    return;
}

var graph = new KinshipGraph();
Link(graph, KinLinkAction.BloodSibling, 1, 2);
Link(graph, KinLinkAction.BloodCousin, 1, 3);
Link(graph, KinLinkAction.AdoptiveParentOfTarget, 10, 11);
Link(graph, KinLinkAction.BloodParentOfTarget, 10, 12);
Link(graph, KinLinkAction.BloodParentOfTarget, 13, 14);
graph.SetMarried(10, 13, 0);
Link(graph, KinLinkAction.Clutchmate, 20, 21);
Link(graph, KinLinkAction.Clutchmate, 22, 23);
Link(graph, KinLinkAction.SwornSibling, 30, 31);
Link(graph, KinLinkAction.MentorOfTarget, 32, 33);
Link(graph, KinLinkAction.BloodParentOfTarget, 41, 42);
graph.SetMarried(40, 42, 0);
graph.MarkDeceased(42);
graph.SetMarried(40, 43, 1);
Link(graph, KinLinkAction.BloodParentOfTarget, 51, 52);
Link(graph, KinLinkAction.BloodParentOfTarget, 51, 53);
Link(graph, KinLinkAction.BloodParentOfTarget, 52, 54);
Link(graph, KinLinkAction.BloodParentOfTarget, 53, 55);
Link(graph, KinLinkAction.BloodParentOfTarget, 54, HighId);
Check(graph.IsVirtualNode(VirtualExample), "The sibling fixture must contain an unseen ancestor.");
Check(graph.IsDeceased(42), "The widowhood fixture must contain a deceased spouse.");

Expect(graph, 1, 2, KinRelationKind.Sibling);
Expect(graph, 1, 3, KinRelationKind.Cousin);
Expect(graph, 11, 10, KinRelationKind.Parent, adoptive: true);
Expect(graph, 11, 13, KinRelationKind.StepParent);
Expect(graph, 13, 11, KinRelationKind.StepChild);
Expect(graph, 12, 14, KinRelationKind.StepSibling);
Expect(graph, 40, 41, KinRelationKind.ParentInLaw);
Expect(graph, 54, 51, KinRelationKind.Grandparent);
Expect(graph, 55, HighId, KinRelationKind.ExtendedKin);
Expect(graph, 40, 42, KinRelationKind.Spouse);
Expect(graph, 20, 21, KinRelationKind.Clutchmate);
Expect(graph, 20, 22, KinRelationKind.None);
Expect(graph, 30, 31, KinRelationKind.SwornSibling);
Expect(graph, 33, 32, KinRelationKind.Mentor);
Expect(graph, 32, 33, KinRelationKind.Apprentice);

ulong[] profiles = [0, VirtualExample, 1, 2, 3, 10, 11, 12, 13, 14, 20, 21, 22, 23,
    30, 31, 32, 33, 40, 41, 43, 51, 52, 53, 54, 55, HighId, 999, 1]; // No profile for deceased 42.
ulong[] observers = [.. profiles, 42];
byte[] snapshot = Capture(graph);
CheckAll("relationship matrix", graph, profiles, observers);
Check(snapshot.SequenceEqual(Capture(graph)), "Indexing mutated serialized kinship state.");
graph = Reload(snapshot);
CheckAll("reloaded relationships", graph, profiles, observers);
Check(graph.RemoveLink(10, 13), "Could not remove active marriage.");
Check(graph.RemoveLink(40, 42), "Could not remove archived marriage.");
Check(graph.RemoveLink(30, 31), "Could not remove sworn kin link.");
Expect(graph, 12, 14, KinRelationKind.None);
CheckAll("divorce and removal", graph, profiles, observers);
graph.Clear();
CheckAll("cleared graph", graph, profiles, observers);

// The reader accepts one-way entries and virtual IDs in these particular tables.
Field<SortedDictionary<ulong, ulong>>(graph, "_spouses").Add(65, 66);
Field<SortedDictionary<ulong, uint>>(graph, "_clutches").Add(67, 0);
Field<SortedDictionary<ulong, uint>>(graph, "_clutches").Add(68, 0);
Link(graph, KinLinkAction.BloodSibling, 61, 62);
Field<SortedSet<(ulong, ulong)>>(graph, "_mentorships").Add((60, VirtualExample));
Field<SortedSet<(ulong, ulong)>>(graph, "_swornKin").Add((0, 60));
graph = Reload(Capture(graph));
Check(graph.AllRelativesOf(60, []).Any(x => x.TargetId == VirtualExample), "Malformed fixture must exercise the original extra pass.");
CheckAll("asymmetric and malformed saved entries", graph, [60, 61, 62, 65, 66, 67, 68],
    [0, 60, 61, 62, 65, 66, 67, 68, VirtualExample]);

ulong[] randomProfiles = Enumerable.Range(1, 40).Select(i => (ulong)i).ToArray();
foreach (int seed in new[] { 141, 181, 442, 605 })
{
    var rng = new Random(seed);
    graph = new KinshipGraph();
    var actions = Enum.GetValues<KinLinkAction>();
    int accepted = 0;
    for (int step = 0; step < 100; step++)
    {
        ulong a = (ulong)rng.Next(1, 42);
        ulong b = (ulong)rng.Next(1, 42);
        switch (rng.Next(6))
        {
            case 0: graph.RemoveLink(a, b); break;
            case 1: graph.MarkDeceased(a); break;
            default:
                var action = actions[rng.Next(actions.Length)];
                if (graph.TryApplyLink(action, a, b, Speaker(action), Speaker(action), step, out _)) accepted++;
                break;
        }
        CheckAll($"random seed {seed}, mutation {step}", graph, randomProfiles, [.. randomProfiles, 41]);
        if (step % 19 == 0)
        {
            graph = Reload(Capture(graph));
            CheckAll($"random seed {seed}, reload {step}", graph, randomProfiles, [.. randomProfiles, 41]);
        }
    }
    Check(accepted >= 10, $"Too few valid mutations for seed {seed}.");
}
Console.WriteLine("PASS relationship matrix, reload, removal, malformed data, and 400 seeded mutation steps.");

var harmony = new Harmony(PerformanceMod.Id);
var buildView = AccessTools.DeclaredMethod(typeof(LivingVoicesSystem), "BuildView");
ViewPatch.Install(harmony, Console.WriteLine);
Check(Harmony.GetPatchInfo(buildView)?.Transpilers.Any(patch => patch.owner == harmony.Id) == true,
    "Harmony did not apply the expected BuildView rewrite.");
ViewPatch.Uninstall(harmony);
Check(Harmony.GetPatchInfo(buildView)?.Owners.Contains(harmony.Id) != true, "Harmony rollback did not remove the rewrite.");
Console.WriteLine("PASS real Release BuildView transpiler installation and removal.");

const int size = 1257;
ulong[] stressIds = Enumerable.Range(1, size).Select(i => (ulong)i).ToArray();
graph = new KinshipGraph();
for (ulong i = 1; i <= 160; i += 4)
{
    Link(graph, KinLinkAction.BloodSibling, i, i + 1);
    Link(graph, KinLinkAction.BloodCousin, i, i + 2);
    Link(graph, KinLinkAction.MentorOfTarget, i + 2, i + 3);
}
Stress("sparse", graph, stressIds);
graph = new KinshipGraph();
for (ulong i = 1; i < size; i++) Link(graph, KinLinkAction.MentorOfTarget, i, i + 1);
Stress("single component", graph, stressIds);

static SpeciesInfo Speaker(KinLinkAction action) => action == KinLinkAction.Clutchmate
    ? new SpeciesInfo("hiver", "Hiver", SpeciesKinModel.Clutch, false)
    : new SpeciesInfo("human", "Human", SpeciesKinModel.Lineage, true);

static void Link(KinshipGraph graph, KinLinkAction action, ulong a, ulong b) =>
    Check(graph.TryApplyLink(action, a, b, Speaker(action), Speaker(action), 0, out string error), $"{action} {a}->{b}: {error}");

static void Expect(KinshipGraph graph, ulong a, ulong b, KinRelationKind kind, bool adoptive = false) =>
    Check(graph.Resolve(a, b) == new KinResolution(kind, adoptive), $"Expected {kind} ({adoptive}) for {a}->{b}, got {graph.Resolve(a, b)}.");

static void CheckAll(string label, KinshipGraph graph, ulong[] profiles, ulong[] observers)
{
    var index = new RelativeCandidates(graph);
    foreach (ulong id in observers)
        Check(graph.AllRelativesOf(id, profiles).SequenceEqual(index.Resolve(graph, id, out _)), $"{label}: observer {id}");
}

static T Field<T>(KinshipGraph graph, string name) => (T)(typeof(KinshipGraph)
    .GetField(name, BindingFlags.Instance | BindingFlags.NonPublic)?.GetValue(graph) ?? throw new MissingFieldException(name));

static byte[] Capture(KinshipGraph graph)
{
    using var stream = new MemoryStream();
    using var writer = new BinaryWriter(stream);
    graph.Write(writer);
    return stream.ToArray();
}

static KinshipGraph Reload(byte[] bytes)
{
    using var reader = new BinaryReader(new MemoryStream(bytes));
    var graph = new KinshipGraph();
    graph.Read(reader);
    Check(reader.BaseStream.Position == reader.BaseStream.Length, "Graph reader left unread bytes.");
    return graph;
}

static void Stress(string label, KinshipGraph graph, ulong[] ids)
{
    CheckAll(label, graph, ids, ids);
    const int runs = 5;
    var plain = new (double Ms, long Bytes, int Pairs)[runs];
    var indexed = new (double Ms, long Bytes, int Pairs)[runs];
    for (int i = 0; i < runs; i++)
    {
        plain[i] = Measure(false);
        indexed[i] = Measure(true);
    }
    Console.WriteLine($"PASS {ids.Length} profiles ({label}), {runs} timed refreshes per path.");
    Print("original", plain);
    Print("indexed", indexed);

    (double, long, int) Measure(bool useIndex)
    {
        long start = Stopwatch.GetTimestamp();
        long allocated = GC.GetAllocatedBytesForCurrentThread();
        var index = useIndex ? new RelativeCandidates(graph) : null;
        int pairs = 0;
        foreach (ulong id in ids)
        {
            if (index is null) graph.AllRelativesOf(id, ids);
            else
            {
                index.Resolve(graph, id, out int count);
                pairs += count;
            }
        }
        return (Stopwatch.GetElapsedTime(start).TotalMilliseconds, GC.GetAllocatedBytesForCurrentThread() - allocated,
            useIndex ? pairs : ids.Length * (ids.Length - 1));
    }

    static void Print(string path, (double Ms, long Bytes, int Pairs)[] values) =>
        Console.WriteLine($"  {path,-8} median {values.Select(x => x.Ms).Order().ElementAt(runs / 2):F3} ms, " +
            $"{values.Select(x => x.Bytes).Order().ElementAt(runs / 2):N0} bytes, {values[0].Pairs:N0} candidate pairs");
}

static void Check(bool result, string message)
{
    if (!result) throw new InvalidOperationException(message);
}
