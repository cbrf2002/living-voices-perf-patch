using System.Reflection;
using HarmonyLib;
using LivingVoices;

namespace LivingVoicesPerf;

internal sealed class RelativeCandidates
{
    private static readonly AccessTools.FieldRef<KinshipGraph, SortedDictionary<ulong, List<ParentEdge>>> Parents =
        AccessTools.FieldRefAccess<KinshipGraph, SortedDictionary<ulong, List<ParentEdge>>>("_parents");
    private static readonly AccessTools.FieldRef<KinshipGraph, SortedDictionary<ulong, uint>> Clutches =
        AccessTools.FieldRefAccess<KinshipGraph, SortedDictionary<ulong, uint>>("_clutches");
    private static readonly AccessTools.FieldRef<KinshipGraph, SortedDictionary<ulong, ulong>> Spouses =
        AccessTools.FieldRefAccess<KinshipGraph, SortedDictionary<ulong, ulong>>("_spouses");
    private static readonly AccessTools.FieldRef<KinshipGraph, SortedDictionary<ulong, List<ulong>>> LateSpouses =
        AccessTools.FieldRefAccess<KinshipGraph, SortedDictionary<ulong, List<ulong>>>("_lateSpouses");
    private static readonly AccessTools.FieldRef<KinshipGraph, SortedSet<(ulong, ulong)>> SwornKin =
        AccessTools.FieldRefAccess<KinshipGraph, SortedSet<(ulong, ulong)>>("_swornKin");
    private static readonly AccessTools.FieldRef<KinshipGraph, SortedSet<(ulong, ulong)>> Mentorships =
        AccessTools.FieldRefAccess<KinshipGraph, SortedSet<(ulong, ulong)>>("_mentorships");
    private static readonly Func<KinshipGraph, HashSet<ulong>> CollectGraphIds =
        (typeof(KinshipGraph).GetMethod("CollectAllGraphRealIds", BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new MissingMethodException(nameof(KinshipGraph), "CollectAllGraphRealIds"))
        .CreateDelegate<Func<KinshipGraph, HashSet<ulong>>>();

    private readonly Dictionary<ulong, List<ulong>> byObserver = [];

    internal RelativeCandidates(KinshipGraph graph)
    {
        var roots = new Dictionary<ulong, ulong>();
        var sizes = new Dictionary<ulong, int>();

        ulong Find(ulong id)
        {
            if (roots.TryAdd(id, id)) sizes.Add(id, 1);
            ulong root = id;
            while (roots[root] != root) root = roots[root];
            while (id != root)
            {
                ulong next = roots[id];
                roots[id] = root;
                id = next;
            }
            return root;
        }

        void Join(ulong a, ulong b)
        {
            ulong first = Find(a);
            ulong second = Find(b);
            if (first == second) return;
            if (sizes[first] < sizes[second]) (first, second) = (second, first);
            roots[second] = first;
            sizes[first] += sizes[second];
        }

        // Each positive Resolve predicate implies a path through these tables.
        // Include unseen ancestors and both ends of one-way edges in that path.
        foreach (var (child, edges) in Parents(graph))
            foreach (var edge in edges)
                Join(child, edge.ParentId);

        var clutchMembers = new Dictionary<uint, ulong>();
        foreach (var (member, clutch) in Clutches(graph))
            if (clutch != 0 && !clutchMembers.TryAdd(clutch, member))
                Join(clutchMembers[clutch], member);

        foreach (var (a, b) in Spouses(graph)) Join(a, b);
        foreach (var (a, spouses) in LateSpouses(graph))
            foreach (ulong b in spouses)
                Join(a, b);
        foreach (var (a, b) in SwornKin(graph)) Join(a, b);
        foreach (var (mentor, apprentice) in Mentorships(graph)) Join(mentor, apprentice);

        // Match the original second pass exactly, including malformed saved entries
        // that it accepts from the sworn-kin or mentorship tables.
        var byRoot = new Dictionary<ulong, List<ulong>>();
        foreach (ulong id in CollectGraphIds(graph))
        {
            if (id == 0) continue;
            ulong root = Find(id);
            if (!byRoot.TryGetValue(root, out var component))
                byRoot.Add(root, component = []);
            component.Add(id);
            byObserver.Add(id, component);
        }
    }

    internal List<(ulong TargetId, KinResolution Resolution)> Resolve(KinshipGraph graph, ulong observer,
        out int candidateCount)
    {
        var results = new List<(ulong TargetId, KinResolution Resolution)>();
        candidateCount = 0;
        if (observer == 0 || graph.IsVirtualNode(observer) || !byObserver.TryGetValue(observer, out var candidates))
            return results;

        candidateCount = candidates.Count - 1;
        foreach (ulong target in candidates)
        {
            if (target == observer) continue;
            var relation = graph.Resolve(observer, target);
            if (relation.Any) results.Add((target, relation));
        }

        results.Sort(static (a, b) =>
        {
            int result = ((int)a.Resolution.Kind).CompareTo((int)b.Resolution.Kind);
            return result != 0 ? result : a.TargetId.CompareTo(b.TargetId);
        });
        return results;
    }
}
