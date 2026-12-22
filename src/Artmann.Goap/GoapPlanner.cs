using System.Runtime.CompilerServices;

namespace Artmann.Goap;

// Searches backward from a goal to what is already true. The same input always gives the same plan.
// Reuses its buffers, so use one planner per thread.
public sealed class GoapPlanner<TContext>
{
    public const int MaxActions = 13;

    // Each depth has its own buffers, so a deeper search never changes a list a shallower one still reads.
    // One more than MaxActions, for the search that finds nothing left to do.
    private readonly Level[] _levels = Enumerable.Range(0, MaxActions + 1).Select(_ => new Level()).ToArray();

    // One index per list of actions, kept for as long as the list is, so agents with their own actions can
    // share a planner. _index is the one for the list being resolved.
    private readonly ConditionalWeakTable<IReadOnlyList<IGoapAction<TContext>>, ActionIndex> _indexes = new();
    private ActionIndex _index = new();

    // Scratch for indexing an action.
    private readonly List<GoapEffect> _changes = [];
    private readonly List<GoapCondition> _needs = [];

    // The cost and depth at which the search met each set of conditions.
    private readonly SeenConditions _seen = new();

    // The cheapest plan of the goal being searched, and of the best goal so far.
    private List<IGoapAction<TContext>> _bestActions = [];
    private int? _bestCost;
    private List<IGoapAction<TContext>> _chosenActions = [];

    // The cheapest plan for the most important active, unmet goal that has one. Earlier goals and actions win ties.
    // A list of actions is indexed when it is first seen and again when it holds other actions, so keep the list
    // between calls. An action's preconditions, effects and cost must stay the same while it is in a list.
    // The same plan object is returned for as long as a list's plan stays the same.
    public GoapPlan<TContext>? Resolve(TContext context, WorldState world, IReadOnlyList<GoapGoal> goals,
        IReadOnlyList<IGoapAction<TContext>> actions)
    {
        _index = Index(actions);
        foreach (var candidate in _index.Candidates)
        {
            candidate.IsViable = null;
        }

        GoapGoal? chosen = null;
        var chosenPriority = 0;
        var chosenCost = 0;
        for (var i = 0; i < goals.Count; i++)
        {
            var goal = goals[i];
            var desired = goal.Desired(world);
            var priority = goal.Priority(world);
            if (!goal.IsActive(world) || desired.IsMet(world) || (chosen is not null && priority < chosenPriority))
            {
                continue;
            }

            _seen.Clear();
            _bestCost = null;
            _levels[0].Desired.Clear();
            _levels[0].Desired.Add(desired);
            Search(context, world, 0, 0);
            if (_bestCost is { } cost && (chosen is null || priority > chosenPriority || cost < chosenCost))
            {
                chosen = goal;
                chosenPriority = priority;
                chosenCost = cost;
                (_chosenActions, _bestActions) = (_bestActions, _chosenActions);
            }
        }

        if (chosen is null)
        {
            return null;
        }

        if (!IsChosen(_index.LastPlan, chosen, chosenCost))
        {
            _index.LastPlan = new GoapPlan<TContext>(chosen, _chosenActions.ToArray(), chosenCost);
        }

        return _index.LastPlan;
    }

    private bool IsChosen([System.Diagnostics.CodeAnalysis.NotNullWhen(true)] GoapPlan<TContext>? plan, GoapGoal goal, int cost)
    {
        if (plan is null || !ReferenceEquals(plan.Goal, goal) || plan.Cost != cost
            || plan.Actions.Count != _chosenActions.Count)
        {
            return false;
        }

        for (var i = 0; i < _chosenActions.Count; i++)
        {
            if (!ReferenceEquals(plan.Actions[i], _chosenActions[i]))
            {
                return false;
            }
        }

        return true;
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
            if (condition.IsMet(world) && _index.LoweredFacts.Contains(condition.Fact))
            {
                TryCandidates(context, world, condition.Fact, depth, cost);
            }
        }
    }

    private void TryCandidates(TContext context, WorldState world, string fact, int depth, int cost)
    {
        if (!_index.CandidatesByFact.TryGetValue(fact, out var candidates))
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
            Regress(level.Desired, candidate, world, _levels[depth + 1].Desired);
            Search(context, world, depth + 1, cost + candidate.Cost);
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
            if (!condition.IsMet(world) && !_index.CandidatesByFact.ContainsKey(condition.Fact))
            {
                return false;
            }
        }

        return true;
    }

    // What must be true before the action: its changes lower what is desired, then its needs raise it.
    // Desired facts stay ahead of new needs, which decides what the plan does first.
    private void Regress(List<GoapCondition> desired, Candidate candidate, WorldState world, List<GoapCondition> before)
    {
        before.Clear();
        before.AddRange(desired);

        var changes = candidate.Changes;
        for (var i = 0; i < before.Count; i++)
        {
            for (var j = 0; j < changes.Length; j++)
            {
                if (changes[j].Fact == before[i].Fact)
                {
                    before[i] = new GoapCondition(before[i].Fact, before[i].Minimum - changes[j].Amount);
                    break;
                }
            }
        }

        foreach (var need in candidate.Needs)
        {
            Require(before, need);
        }

        // What holds now keeps holding when it asks for nothing, because no fact is taken below zero, or when
        // no action lowers its fact.
        for (var i = before.Count - 1; i >= 0; i--)
        {
            var condition = before[i];
            if (condition.IsMet(world) && (condition.Minimum <= 0f || !_index.LoweredFacts.Contains(condition.Fact)))
            {
                before.RemoveAt(i);
            }
        }
    }

    // Adds the condition, or raises the one already there for its fact.
    private static void Require(List<GoapCondition> conditions, GoapCondition condition)
    {
        var index = IndexOf(conditions, condition.Fact);
        if (index < 0)
        {
            conditions.Add(condition);
        }
        else if (condition.Minimum > conditions[index].Minimum)
        {
            conditions[index] = condition;
        }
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

    // The index for the list, made or made again when the list holds other actions than the index does.
    private ActionIndex Index(IReadOnlyList<IGoapAction<TContext>> actions)
    {
        if (!_indexes.TryGetValue(actions, out var index))
        {
            index = new ActionIndex();
            _indexes.Add(actions, index);
        }
        else if (index.Holds(actions))
        {
            return index;
        }

        index.Clear();
        for (var i = 0; i < actions.Count; i++)
        {
            if (actions[i].Cost < 0)
            {
                throw new ArgumentException($"Action '{actions[i].Id}' has a negative cost.", nameof(actions));
            }
        }

        for (var i = 0; i < actions.Count; i++)
        {
            var candidate = ToCandidate(actions[i]);
            index.Candidates.Add(candidate);
            foreach (var change in candidate.Changes)
            {
                if (change.Amount < 0f)
                {
                    index.LoweredFacts.Add(change.Fact);
                    continue;
                }

                if (!index.CandidatesByFact.TryGetValue(change.Fact, out var candidates))
                {
                    index.CandidatesByFact[change.Fact] = candidates = [];
                }

                candidates.Add(candidate);
            }
        }

        return index;
    }

    private Candidate ToCandidate(IGoapAction<TContext> action)
    {
        // An action that changes a fact more than once counts by the sum.
        _changes.Clear();
        var effects = action.Effects;
        for (var i = 0; i < effects.Count; i++)
        {
            var index = IndexOf(_changes, effects[i].Fact);
            if (index < 0)
            {
                _changes.Add(effects[i]);
            }
            else
            {
                _changes[index] = new GoapEffect(effects[i].Fact, _changes[index].Amount + effects[i].Amount);
            }
        }

        _changes.RemoveAll(static change => change.Amount == 0f);

        // No fact goes below zero, so an action needs at least as much of a fact as it takes.
        _needs.Clear();
        var preconditions = action.Preconditions;
        for (var i = 0; i < preconditions.Count; i++)
        {
            Require(_needs, preconditions[i]);
        }

        foreach (var change in _changes)
        {
            if (change.Amount < 0f)
            {
                Require(_needs, new GoapCondition(change.Fact, -change.Amount));
            }
        }

        return new Candidate(action, action.Cost, _changes.ToArray(), _needs.ToArray());
    }

    private static int IndexOf(List<GoapEffect> changes, string fact)
    {
        for (var i = 0; i < changes.Count; i++)
        {
            if (changes[i].Fact == fact)
            {
                return i;
            }
        }

        return -1;
    }

    // The actions that raise a fact, in the order they were given, and the facts that some action lowers.
    private sealed class ActionIndex
    {
        public List<Candidate> Candidates { get; } = [];
        public Dictionary<string, List<Candidate>> CandidatesByFact { get; } = new();
        public HashSet<string> LoweredFacts { get; } = [];

        // The plan last made for the list, returned again for as long as Resolve comes to the same one.
        public GoapPlan<TContext>? LastPlan { get; set; }

        // False when actions were added, removed or replaced since the index was made.
        public bool Holds(IReadOnlyList<IGoapAction<TContext>> actions)
        {
            if (actions.Count != Candidates.Count)
            {
                return false;
            }

            for (var i = 0; i < actions.Count; i++)
            {
                if (!ReferenceEquals(actions[i], Candidates[i].Action))
                {
                    return false;
                }
            }

            return true;
        }

        public void Clear()
        {
            Candidates.Clear();
            CandidatesByFact.Clear();
            LoweredFacts.Clear();
        }
    }

    private sealed class Candidate(IGoapAction<TContext> action, int cost, GoapEffect[] changes, GoapCondition[] needs)
    {
        public IGoapAction<TContext> Action => action;
        public int Cost => cost;

        // What the action adds to each fact it changes, all its effects on that fact taken together.
        public GoapEffect[] Changes => changes;

        // One condition per fact: the most its preconditions ask for, and no less than it takes.
        public GoapCondition[] Needs => needs;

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
