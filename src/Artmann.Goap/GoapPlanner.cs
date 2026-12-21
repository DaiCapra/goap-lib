namespace Artmann.Goap;

// Searches backward from a goal to what is already true. The same input always gives the same plan.
// Reuses its buffers, so use one planner per thread.
public sealed class GoapPlanner<TContext>
{
    public const int MaxActions = 13;

    // Each depth has its own buffers, so a deeper search never changes a list a shallower one still reads.
    // One more than MaxActions, for the search that finds nothing left to do.
    private readonly Level[] _levels = Enumerable.Range(0, MaxActions + 1).Select(_ => new Level()).ToArray();

    // The actions that raise a fact, in the order they were given.
    private readonly Dictionary<string, List<IGoapAction<TContext>>> _actionsByFact = new();
    private IReadOnlyList<IGoapAction<TContext>>? _indexed;

    // The cheapest plan for the most important active, unmet goal that has one. Earlier goals and actions win ties.
    // The list of actions is indexed once: pass a new list to change it.
    public GoapPlan<TContext>? Resolve(TContext context, WorldState world, IReadOnlyList<GoapGoal> goals,
        IReadOnlyList<IGoapAction<TContext>> actions)
    {
        Index(actions);

        GoapPlan<TContext>? best = null;
        var bestPriority = 0;
        for (var i = 0; i < goals.Count; i++)
        {
            var goal = goals[i];
            var desired = goal.Desired(world);
            var priority = goal.Priority(world);
            if (!goal.IsActive(world) || desired.IsMet(world) || (best is not null && priority < bestPriority))
            {
                continue;
            }

            _levels[0].Desired.Clear();
            _levels[0].Desired.Add(desired);
            if (Search(context, world, 0) is { } cost && (best is null || priority > bestPriority || cost < best.Cost))
            {
                best = new GoapPlan<TContext>(goal, _levels[0].Plan.ToArray(), cost);
                bestPriority = priority;
            }
        }

        return best;
    }

    // The lowest cost to meet every desired condition at this depth, or null. Leaves the actions in the level's Plan.
    private int? Search(TContext context, WorldState world, int depth)
    {
        var level = _levels[depth];
        level.Plan.Clear();

        if (FirstUnmet(level.Desired, world) is not { } fact)
        {
            return 0;
        }

        if (depth == MaxActions || !_actionsByFact.TryGetValue(fact, out var candidates))
        {
            return null;
        }

        int? bestCost = null;
        foreach (var action in candidates)
        {
            if (!action.IsViable(context, world))
            {
                continue;
            }

            var before = _levels[depth + 1];
            Regress(level.Desired, action, before.Desired);
            var cost = Search(context, world, depth + 1) + action.Cost;
            if (cost is null || cost >= bestCost)
            {
                continue;
            }

            bestCost = cost;
            level.Plan.Clear();
            level.Plan.AddRange(before.Plan);
            level.Plan.Add(action);
        }

        return bestCost;
    }

    private static string? FirstUnmet(List<GoapCondition> desired, WorldState world)
    {
        foreach (var condition in desired)
        {
            if (!condition.IsMet(world))
            {
                return condition.Fact;
            }
        }

        return null;
    }

    // What must be true before the action: its effects lower what is desired, then its preconditions raise it.
    // Desired facts stay ahead of new preconditions, which decides what the plan does first.
    private static void Regress(List<GoapCondition> desired, IGoapAction<TContext> action, List<GoapCondition> before)
    {
        const float nothing = float.NegativeInfinity;

        before.Clear();
        before.AddRange(desired);

        for (var i = 0; i < action.Effects.Count; i++)
        {
            var effect = action.Effects[i];
            var index = IndexOf(before, effect.Fact);
            if (index >= 0)
            {
                var left = before[index].Minimum - effect.Amount;
                before[index] = new GoapCondition(effect.Fact, left > 0f ? left : nothing);
            }
        }

        for (var i = 0; i < action.Preconditions.Count; i++)
        {
            var condition = action.Preconditions[i];
            var index = IndexOf(before, condition.Fact);
            if (index < 0)
            {
                before.Add(condition);
            }
            else if (condition.Minimum > before[index].Minimum)
            {
                before[index] = condition;
            }
        }

        before.RemoveAll(static condition => condition.Minimum == nothing);
    }

    private static int IndexOf(List<GoapCondition> conditions, string fact)
    {
        for (var i = 0; i < conditions.Count; i++)
        {
            if (conditions[i].Fact == fact)
            {
                return i;
            }
        }

        return -1;
    }

    private void Index(IReadOnlyList<IGoapAction<TContext>> actions)
    {
        if (ReferenceEquals(_indexed, actions))
        {
            return;
        }

        _indexed = actions;
        _actionsByFact.Clear();
        foreach (var action in actions)
        {
            foreach (var fact in action.Effects.Where(effect => effect.Amount > 0f).Select(effect => effect.Fact).Distinct())
            {
                if (!_actionsByFact.TryGetValue(fact, out var candidates))
                {
                    _actionsByFact[fact] = candidates = [];
                }

                candidates.Add(action);
            }
        }
    }

    private sealed class Level
    {
        public List<GoapCondition> Desired { get; } = [];
        public List<IGoapAction<TContext>> Plan { get; } = [];
    }
}
