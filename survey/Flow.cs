using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.FlowAnalysis;
using Microsoft.CodeAnalysis.Operations;

/// <summary>
/// Which ref structs are still needed after each block of a method. A finally block continues to a different place for
/// each way into it, so it is not a plain successor. It is summarized instead: what it needs, and what it replaces.
/// </summary>
sealed class Flow
{
    readonly ControlFlowGraph _graph;
    readonly Dictionary<ControlFlowRegion, (HashSet<object> Needs, HashSet<object> Replaces)> _finally = [];
    readonly HashSet<object>[] _liveIn;

    public Flow(ControlFlowGraph graph)
    {
        _graph = graph;

        // The end of a finally block goes on to every place that some branch reaches through it.
        ILookup<ControlFlowRegion, int> exits = graph.Blocks.SelectMany(Branches).Where(b => b.Destination is not null)
            .SelectMany(b => b.FinallyRegions.Select(r => (Region: r, b.Destination!.Ordinal))).ToLookup(e => e.Region, e => e.Ordinal);
        _liveIn = Solve(0, graph.Blocks.Length - 1, (end, liveIn) => EnclosingFinally(end) is { } region ? exits[region].SelectMany(d => liveIn[d]) : []);
        _exits = exits;
    }

    readonly ILookup<ControlFlowRegion, int> _exits;

    public HashSet<object> LiveAfter(BasicBlock block) =>
        LiveAfter(block, _liveIn, EnclosingFinally(block) is { } region ? _exits[region].SelectMany(d => _liveIn[d]) : []);

    HashSet<object>[] Solve(int first, int last, Func<BasicBlock, HashSet<object>[], IEnumerable<object>> afterFinally)
    {
        var liveIn = new HashSet<object>[_graph.Blocks.Length];
        for (int i = 0; i < liveIn.Length; i++)
            liveIn[i] = [];

        for (bool changed = true; changed;)
        {
            changed = false;
            for (int i = last; i >= first; i--)
            {
                BasicBlock block = _graph.Blocks[i];
                HashSet<object> live = LiveAfter(block, liveIn, afterFinally(block, liveIn));
                Finder.Walk(block, live, null);
                changed |= !live.SetEquals(liveIn[i]);
                liveIn[i] = live;
            }
        }

        return liveIn;
    }

    HashSet<object> LiveAfter(BasicBlock block, HashSet<object>[] liveIn, IEnumerable<object> afterFinally)
    {
        HashSet<object> live = [];
        // An exception can leave any block of a try for its catch, filter or finally.
        for (ControlFlowRegion? region = block.EnclosingRegion; region is { Kind: not ControlFlowRegionKind.Root }; region = region.EnclosingRegion)
        {
            if (region.Kind != ControlFlowRegionKind.Try)
                continue;
            foreach (ControlFlowRegion handler in region.EnclosingRegion!.NestedRegions.Where(r => r != region))
                live.UnionWith(handler.Kind == ControlFlowRegionKind.Finally ? Summary(handler).Needs : liveIn[handler.FirstBlockOrdinal]);
        }

        foreach (ControlFlowBranch branch in Branches(block))
        {
            IEnumerable<object> rest = branch.Destination is { } destination ? liveIn[destination.Ordinal]
                : branch.Semantics == ControlFlowBranchSemantics.StructuredExceptionHandling ? afterFinally : [];
            foreach (ControlFlowRegion region in branch.FinallyRegions.Reverse())
            {
                var (needs, replaces) = Summary(region);
                rest = [.. rest.Except(replaces), .. needs];
            }

            live.UnionWith(rest);
        }

        return live;
    }

    (HashSet<object> Needs, HashSet<object> Replaces) Summary(ControlFlowRegion region)
    {
        if (!_finally.TryGetValue(region, out var summary))
        {
            object[] written = [.. _graph.Blocks.Where(b => b.Ordinal >= region.FirstBlockOrdinal && b.Ordinal <= region.LastBlockOrdinal)
                .SelectMany(Finder.Roots).SelectMany(r => r.DescendantsAndSelf()).Select(Finder.Written).OfType<object>()];
            summary = (LiveAtStart(region, []), [.. written.Except(LiveAtStart(region, written))]);
            _finally[region] = summary;
        }

        return summary;
    }

    HashSet<object> LiveAtStart(ControlFlowRegion region, object[] after) =>
        Solve(region.FirstBlockOrdinal, region.LastBlockOrdinal, (_, _) => after)[region.FirstBlockOrdinal];

    static IEnumerable<ControlFlowBranch> Branches(BasicBlock block) =>
        ((ControlFlowBranch?[])[block.FallThroughSuccessor, block.ConditionalSuccessor]).OfType<ControlFlowBranch>();

    static ControlFlowRegion? EnclosingFinally(BasicBlock block)
    {
        ControlFlowRegion? region = block.EnclosingRegion;
        while (region is { Kind: not ControlFlowRegionKind.Finally })
            region = region.EnclosingRegion;
        return region;
    }
}

static class TypeExtensions
{
    extension(ITypeSymbol type)
    {
        /// <summary>A ref struct, or a type parameter that allows one.</summary>
        public bool IsSpanLike => type.IsRefLikeType || type is ITypeParameterSymbol { AllowsRefLikeType: true };
    }
}
