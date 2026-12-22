namespace Artmann.Goap;

// Searches backward from a goal to what is already true. The same input always gives the same plan.
// Reuses its buffers, so use one planner per thread.
public sealed class GoapPlanner<TContext>
{
    public const int MaxActions = 13;

    // Each depth has its own buffers, so a deeper search never changes a list a shallower one still reads.
    // One more than MaxActions, for the search that finds nothing left to do.
    private readonly Level[] _levels = Enumerable.Range(0, MaxActions + 1).Select(_ => new Level()).ToArray();

    // The actions that raise a fact, in the order they were given, and the facts that some action lowers.
    private readonly Dictionary<string, List<Candidate>> _candidatesByFact = new();
    private readonly HashSet<string> _loweredFacts = new();
    private readonly List<Candidate> _candidates = [];
    private IReadOnlyList<IGoapAction<TContext>>? _indexed;

    // The cost and depth at which the search met each set of conditions.
    private readonly SeenConditions _seen = new();

    private readonly List<IGoapAction<TContext>> _bestActions = [];
    private int? _bestCost;

    // The cheapest plan for the most important active, unmet goal that has one. Earlier goals and actions win ties.
    // The list of actions is indexed once: pass a new list to change it.
    public GoapPlan<TContext>? Resolve(TContext context, WorldState world, IReadOnlyList<GoapGoal> goals,
        IReadOnlyList<IGoapAction<TContext>> actions)
    {
        Index(actions);
        foreach (var candidate in _candidates)
        {
            candidate.IsViable = null;
        }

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

            _seen.Clear();
            _bestCost = null;
            _levels[0].Desired.Clear();
            _levels[0].Desired.Add(desired);
            Search(context, world, 0, 0);
            if (_bestCost is { } cost && (best is null || priority > bestPriority || cost < best.Cost))
            {
                best = new GoapPlan<TContext>(goal, _bestActions.ToArray(), cost);
                bestPriority = priority;
            }
        }

        return best;
    }

    // Tries every action that can come last before the conditions at this depth hold. Cost is what the actions
    // chosen so far cost. Keeps the first of the cheapest plans in _bestActions.
    private void Search(TContext context, WorldState world, int depth, int cost)
    {
        if (cost >= _bestCost)
        {
            return;
        }

        var desired = _levels[depth].Desired;
        if (AreMet(desired, world))
        {
            KeepPlan(depth, cost);
            return;
        }

        if (depth == MaxActions || !CanAllBeMet(desired, world) || !_seen.Add(desired, cost, depth))
        {
            return;
        }

        foreach (var condition in desired)
        {
            if (!condition.IsMet(world))
            {
                TryCandidates(context, world, condition.Fact, depth, cost);
            }
        }

        // What is met now may be used up on the way, and then be made again last.
        foreach (var condition in desired)
        {
            if (condition.IsMet(world) && _loweredFacts.Contains(condition.Fact))
            {
                TryCandidates(context, world, condition.Fact, depth, cost);
            }
        }
    }

    private void TryCandidates(TContext context, WorldState world, string fact, int depth, int cost)
    {
        if (!_candidatesByFact.TryGetValue(fact, out var candidates))
        {
            return;
        }

        var level = _levels[depth];
        foreach (var candidate in candidates)
        {
            var action = candidate.Action;
            if (!(candidate.IsViable ??= action.IsViable(context, world)))
            {
                continue;
            }

            level.Action = action;
            Regress(level.Desired, action, _levels[depth + 1].Desired);
            Search(context, world, depth + 1, cost + action.Cost);
        }
    }

    // The search runs from the last action to the first.
    private void KeepPlan(int depth, int cost)
    {
        _bestCost = cost;
        _bestActions.Clear();
        for (var i = depth - 1; i >= 0; i--)
        {
            _bestActions.Add(_levels[i].Action!);
        }
    }

    private static bool AreMet(List<GoapCondition> desired, WorldState world)
    {
        foreach (var condition in desired)
        {
            if (!condition.IsMet(world))
            {
                return false;
            }
        }

        return true;
    }

    // False when something is missing that no action makes.
    private bool CanAllBeMet(List<GoapCondition> desired, WorldState world)
    {
        foreach (var condition in desired)
        {
            if (!condition.IsMet(world) && !_candidatesByFact.ContainsKey(condition.Fact))
            {
                return false;
            }
        }

        return true;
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

        _indexed = null;
        _candidates.Clear();
        _candidatesByFact.Clear();
        _loweredFacts.Clear();
        foreach (var action in actions)
        {
            var candidate = new Candidate(action);
            _candidates.Add(candidate);
            foreach (var fact in action.Effects.Where(effect => effect.Amount > 0f).Select(effect => effect.Fact).Distinct())
            {
                if (!_candidatesByFact.TryGetValue(fact, out var candidates))
                {
                    _candidatesByFact[fact] = candidates = [];
                }

                candidates.Add(candidate);
            }

            _loweredFacts.UnionWith(action.Effects.Where(effect => effect.Amount < 0f).Select(effect => effect.Fact));
        }

        _indexed = actions;
    }

    private sealed class Candidate(IGoapAction<TContext> action)
    {
        public IGoapAction<TContext> Action => action;

        // Asked at most once per decision. Null until then.
        public bool? IsViable { get; set; }
    }

    private sealed class Level
    {
        public List<GoapCondition> Desired { get; } = [];

        // The action being tried at this depth.
        public IGoapAction<TContext>? Action { get; set; }
    }
}
