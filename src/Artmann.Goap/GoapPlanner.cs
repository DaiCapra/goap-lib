using System.Runtime.CompilerServices;

namespace Artmann.Goap;

// Searches backward from a goal to what is already true, cheapest first. The same input always gives the same plan.
// Reuses its buffers, so use one planner per thread.
public sealed class GoapPlanner<TContext>
{
    public const int MaxActions = 13;
    public const int DefaultMaxSearched = 20000;

    // One index per list of actions, kept for as long as the list is, so agents with their own actions can
    // share a planner. _index is the one for the list being resolved.
    private readonly ConditionalWeakTable<IReadOnlyList<IGoapAction<TContext>>, ActionIndex> _indexes = new();
    private ActionIndex _index = new();

    // Scratch for indexing an action.
    private readonly List<GoapEffect> _changes = [];
    private readonly List<GoapCondition> _needs = [];

    // The decision being made. It is done when there is none.
    private TContext _context = default!;
    private WorldState _world = new();
    private readonly WorldState _snapshot = new();
    private IReadOnlyList<GoapGoal>? _goals;

    // The goal searched last. Goals are searched from the most important, and from the first among equals.
    private int _lastGoal;
    private int _lastPriority;
    private GoapGoal? _goal;
    private int _priority;
    private GoapGoal? _chosen;
    private int _chosenPriority;
    private int _chosenCost;

    // The search for one goal. Every set of conditions it comes to is a node, with its conditions in _conditions.
    // _open is a heap of the nodes still to look into, the most promising first.
    private readonly List<Node> _nodes = [];
    private readonly List<GoapCondition> _conditions = [];
    private readonly List<int> _open = [];
    private int _costLimit;
    private int _searched;

    // The conditions of the node being looked into, and of the one being made from it.
    private readonly List<GoapCondition> _desired = [];
    private readonly List<GoapCondition> _before = [];

    // The cost and depth at which the search met each set of conditions.
    private readonly SeenConditions _seen = new();

    // The cheapest plan of the goal being searched, and of the best goal so far.
    private List<IGoapAction<TContext>> _bestActions = [];
    private List<IGoapAction<TContext>> _chosenActions = [];

    // The most sets of conditions to look into for one goal. A goal that takes more counts as having no plan,
    // and LimitReached tells.
    public int MaxSearched { get; set; } = DefaultMaxSearched;

    // True when the last decision gave up on a goal at MaxSearched.
    public bool LimitReached { get; private set; }

    // True from Begin until Continue has returned true.
    public bool IsDeciding => _goals is not null;

    // Goes up by one with every decision started, so a caller can tell whether the one it began is still the
    // planner's.
    public int Decision { get; private set; }

    // What the last decision came to, once Continue has returned true. Null when no goal has a plan.
    public GoapPlan<TContext>? Plan { get; private set; }

    // The cheapest plan for the most important active, unmet goal that has one. Earlier goals and actions win ties.
    // A list of actions is indexed when it is first seen and again when it holds other actions, so keep the list
    // between calls. An action's preconditions, effects and cost must stay the same while it is in a list, or
    // Invalidate must be told. The same plan object is returned for as long as a list's plan stays the same.
    public GoapPlan<TContext>? Resolve(TContext context, WorldState world, IReadOnlyList<GoapGoal> goals,
        IReadOnlyList<IGoapAction<TContext>> actions)
    {
        Start(context, world, goals, actions);
        Continue(int.MaxValue);
        return Plan;
    }

    // Starts the decision Resolve makes, for Continue to work through a part at a time, such as some each frame.
    // It is made for the world as it is now, however the world changes before Continue is done. Starting another
    // decision drops this one.
    public void Begin(TContext context, WorldState world, IReadOnlyList<GoapGoal> goals,
        IReadOnlyList<IGoapAction<TContext>> actions)
    {
        _snapshot.CopyFrom(world);
        Start(context, _snapshot, goals, actions);
    }

    // Looks into at most this many sets of conditions. True when the decision is made and Plan holds it.
    public bool Continue(int budget)
    {
        while (_goals is not null)
        {
            if (_goal is null && !NextGoal())
            {
                Finish();
                break;
            }

            if (!Search(ref budget))
            {
                return false;
            }
        }

        return true;
    }

    // Drops the decision being made, if any.
    public void Cancel()
    {
        _context = default!;
        _world = _snapshot;
        _goals = null;
        _chosen = null;
    }

    // Forgets what is known about the list, for when an action in it changed its preconditions, effects or cost.
    public void Invalidate(IReadOnlyList<IGoapAction<TContext>> actions) => _indexes.Remove(actions);

    private void Start(TContext context, WorldState world, IReadOnlyList<GoapGoal> goals,
        IReadOnlyList<IGoapAction<TContext>> actions)
    {
        _goals = null;
        Decision++;
        _index = Index(actions);
        foreach (var candidate in _index.Candidates)
        {
            candidate.IsViable = null;
        }

        _context = context;
        _world = world;
        _goals = goals;
        _lastGoal = -1;
        _lastPriority = int.MaxValue;
        _goal = null;
        _chosen = null;
        LimitReached = false;
        Plan = null;
    }

    // Sets up the search for the next goal worth one. False when there is none left: every goal was searched,
    // or the ones left are less important than the chosen one.
    private bool NextGoal()
    {
        var next = -1;
        var priority = 0;
        for (var i = 0; i < _goals!.Count; i++)
        {
            var goal = _goals[i];
            var its = goal.Priority(_world);
            var isLeft = its < _lastPriority || (its == _lastPriority && i > _lastGoal);
            if (isLeft && (next < 0 || its > priority) && goal.IsActive(_world) && !goal.Desired(_world).IsMet(_world))
            {
                next = i;
                priority = its;
            }
        }

        if (next < 0 || (_chosen is not null && priority < _chosenPriority))
        {
            return false;
        }

        _lastGoal = next;
        _lastPriority = priority;
        _goal = _goals[next];
        _priority = priority;

        // A goal as important as the chosen one only wins with a cheaper plan.
        _costLimit = _chosen is not null ? _chosenCost : int.MaxValue;
        _searched = 0;
        _nodes.Clear();
        _conditions.Clear();
        _open.Clear();
        _seen.Clear();
        _before.Clear();
        _before.Add(_goal.Desired(_world));
        Push(-1, null, 0, 0, 0);
        return true;
    }

    private void Finish()
    {
        if (_chosen is not null)
        {
            if (!IsChosen(_index.LastPlan))
            {
                _index.LastPlan = new GoapPlan<TContext>(_chosen, _chosenActions.ToArray(), _chosenCost);
            }

            Plan = _index.LastPlan;
        }

        Cancel();
    }

    private bool IsChosen(GoapPlan<TContext>? plan)
    {
        if (plan is null || !ReferenceEquals(plan.Goal, _chosen) || plan.Cost != _chosenCost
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

    // Looks into the most promising sets of conditions of the goal until one is met by the world, which makes
    // the cheapest plan, or none is left. False when the budget ran out first.
    private bool Search(ref int budget)
    {
        while (_open.Count > 0)
        {
            if (budget <= 0)
            {
                return false;
            }

            budget--;
            var index = Pop();
            var node = _nodes[index];
            _desired.Clear();
            for (var i = node.Start; i < node.Start + node.Count; i++)
            {
                _desired.Add(_conditions[i]);
            }

            if (AreMet(_desired))
            {
                Choose(index);
                break;
            }

            // The same set was met again, cheaper or in fewer actions, after this node was made.
            if (_seen.IsBeaten(_desired, node.Cost, node.Depth))
            {
                continue;
            }

            if (_searched++ >= MaxSearched)
            {
                LimitReached = true;
                break;
            }

            Expand(index);
        }

        _goal = null;
        return true;
    }

    // Tries every action that can come last before the conditions in _desired hold.
    private void Expand(int parent)
    {
        var choice = 0;
        for (var i = 0; i < _desired.Count; i++)
        {
            var condition = _desired[i];
            var value = _world.Get(condition.Fact);
            if (value < condition.Minimum)
            {
                choice = TryCandidates(_index.Raising, condition.Fact, parent, choice);
            }
            else if (value > condition.Maximum)
            {
                choice = TryCandidates(_index.Lowering, condition.Fact, parent, choice);
            }
        }

        // What is high enough now may be used up on the way, and then be made again last. What is low enough
        // may be raised on the way, also past the most allowed, and then be lowered again last.
        for (var i = 0; i < _desired.Count; i++)
        {
            var condition = _desired[i];
            var value = _world.Get(condition.Fact);
            if (condition.Minimum != int.MinValue && value >= condition.Minimum && _index.Lowering.ContainsKey(condition.Fact))
            {
                choice = TryCandidates(_index.Raising, condition.Fact, parent, choice);
            }

            if (condition.Maximum != int.MaxValue && value <= condition.Maximum && _index.Raising.ContainsKey(condition.Fact))
            {
                choice = TryCandidates(_index.Lowering, condition.Fact, parent, choice);
            }
        }
    }

    private int TryCandidates(Dictionary<string, Movers> moversByFact, string fact, int parent, int choice)
    {
        if (!moversByFact.TryGetValue(fact, out var movers))
        {
            return choice;
        }

        var node = _nodes[parent];
        foreach (var candidate in movers.Candidates)
        {
            choice++;
            if (!(candidate.IsViable ??= candidate.Action.IsViable(_context, _world)) || !Regress(_desired, candidate, _before))
            {
                continue;
            }

            // Nine bits per action, the last action of the plan in the highest.
            var path = node.Path | ((UInt128)(uint)Math.Min(choice, 511) << (119 - 9 * node.Depth));
            Push(parent, candidate, node.Cost + candidate.Cost, node.Depth + 1, path);
        }

        return choice;
    }

    // Makes a node of the conditions in _before, unless they can't lead to a plan that counts.
    private void Push(int parent, Candidate? candidate, int cost, int depth, UInt128 path)
    {
        if (!Estimate(_before, out var costLeft, out var actionsLeft) || depth + actionsLeft > MaxActions
            || cost + costLeft >= _costLimit || !_seen.Add(_before, cost, depth))
        {
            return;
        }

        var index = _nodes.Count;
        _nodes.Add(new Node(_conditions.Count, _before.Count, cost, depth, parent, candidate, path, cost + costLeft));
        _conditions.AddRange(_before);

        _open.Add(index);
        var at = _open.Count - 1;
        while (at > 0)
        {
            var above = (at - 1) / 2;
            if (!ComesFirst(_open[at], _open[above]))
            {
                break;
            }

            (_open[at], _open[above]) = (_open[above], _open[at]);
            at = above;
        }
    }

    private int Pop()
    {
        var first = _open[0];
        var last = _open.Count - 1;
        _open[0] = _open[last];
        _open.RemoveAt(last);

        var at = 0;
        while (true)
        {
            var left = at * 2 + 1;
            var right = left + 1;
            var least = at;
            if (left < last && ComesFirst(_open[left], _open[least]))
            {
                least = left;
            }

            if (right < last && ComesFirst(_open[right], _open[least]))
            {
                least = right;
            }

            if (least == at)
            {
                return first;
            }

            (_open[at], _open[least]) = (_open[least], _open[at]);
            at = least;
        }
    }

    // The lower estimate of the whole plan's cost first. Then the earlier choice of last action, of the action
    // before it and so on, so that earlier actions win ties.
    private bool ComesFirst(int index, int other)
    {
        var node = _nodes[index];
        var otherNode = _nodes[other];
        if (node.Estimate != otherNode.Estimate)
        {
            return node.Estimate < otherNode.Estimate;
        }

        return node.Path != otherNode.Path ? node.Path < otherNode.Path : index < other;
    }

    // The least the conditions can still cost and take in actions, never more than they will. False when
    // a fact is too low or too high and no action moves it that way.
    private bool Estimate(List<GoapCondition> conditions, out int cost, out int actions)
    {
        var mostCost = 0;
        var allCost = 0;
        var mostActions = 0;
        var allActions = 0;
        foreach (var condition in conditions)
        {
            var value = _world.Get(condition.Fact);
            var below = value < condition.Minimum;
            if (!below && value <= condition.Maximum)
            {
                continue;
            }

            if (!(below ? _index.Raising : _index.Lowering).TryGetValue(condition.Fact, out var movers))
            {
                cost = actions = 0;
                return false;
            }

            // The fact takes this many actions that move it, each at the least cost of one.
            var missing = below ? (long)condition.Minimum - value : (long)value - condition.Maximum;
            var count = (int)Math.Min((missing - 1) / movers.Most + 1, MaxActions + 1);
            mostActions = Math.Max(mostActions, count);
            allActions += count;
            mostCost = Math.Max(mostCost, count * movers.LeastCost);
            allCost += count * movers.LeastCost;
        }

        // One action may count for as many facts as an action changes.
        var shared = _index.MostChanged;
        cost = Math.Max(mostCost, (allCost + shared - 1) / shared);
        actions = Math.Max(mostActions, (allActions + shared - 1) / shared);
        return true;
    }

    // The node's actions run from its own back to the first node's, which is the plan's last.
    private void Choose(int index)
    {
        _bestActions.Clear();
        for (var i = index; _nodes[i].Parent >= 0; i = _nodes[i].Parent)
        {
            _bestActions.Add(_nodes[i].Candidate!.Action);
        }

        _chosen = _goal;
        _chosenPriority = _priority;
        _chosenCost = _nodes[index].Cost;
        (_chosenActions, _bestActions) = (_bestActions, _chosenActions);
    }

    private bool AreMet(List<GoapCondition> desired)
    {
        foreach (var condition in desired)
        {
            if (!condition.IsMet(_world))
            {
                return false;
            }
        }

        return true;
    }

    // What must be true before the action: its changes move what is desired the other way, then its needs
    // narrow it. False when nothing can be both. Desired facts stay ahead of new needs, which decides what the
    // plan does first.
    private bool Regress(List<GoapCondition> desired, Candidate candidate, List<GoapCondition> before)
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
                    var condition = before[i];
                    var least = condition.Minimum == int.MinValue ? int.MinValue : condition.Minimum - changes[j].Amount;
                    var most = condition.Maximum == int.MaxValue ? int.MaxValue : condition.Maximum - changes[j].Amount;
                    before[i] = new GoapCondition(condition.Fact, least, most);
                    break;
                }
            }
        }

        foreach (var need in candidate.Needs)
        {
            if (!Require(before, need))
            {
                return false;
            }
        }

        // What holds now keeps holding when no action can move its fact out: not below a minimum when the
        // minimum asks for nothing, because no fact is taken below zero, or when no action lowers the fact, and
        // not above a maximum when no action raises it.
        for (var i = before.Count - 1; i >= 0; i--)
        {
            var condition = before[i];
            if (condition.IsMet(_world)
                && (condition.Minimum <= 0 || !_index.Lowering.ContainsKey(condition.Fact))
                && (condition.Maximum == int.MaxValue || !_index.Raising.ContainsKey(condition.Fact)))
            {
                before.RemoveAt(i);
            }
        }

        return true;
    }

    // Adds the condition, or narrows the one already there for its fact. False when nothing can meet it.
    private static bool Require(List<GoapCondition> conditions, GoapCondition condition)
    {
        var index = IndexOf(conditions, condition.Fact);
        if (index < 0)
        {
            conditions.Add(condition);
        }
        else
        {
            condition = new GoapCondition(condition.Fact, Math.Max(condition.Minimum, conditions[index].Minimum),
                Math.Min(condition.Maximum, conditions[index].Maximum));
            conditions[index] = condition;
        }

        return condition.Minimum <= condition.Maximum;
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
            // An action that is in the list twice is one candidate, so it is asked once whether it is viable.
            var candidate = index.Find(actions[i]);
            if (candidate is not null)
            {
                index.Candidates.Add(candidate);
                continue;
            }

            candidate = ToCandidate(actions[i]);
            index.Candidates.Add(candidate);
            if (!candidate.CanRun)
            {
                continue;
            }

            foreach (var change in candidate.Changes)
            {
                var moversByFact = change.Amount < 0 ? index.Lowering : index.Raising;
                if (!moversByFact.TryGetValue(change.Fact, out var movers))
                {
                    moversByFact[change.Fact] = movers = new Movers();
                }

                movers.Candidates.Add(candidate);
                movers.LeastCost = Math.Min(movers.LeastCost, candidate.Cost);
                movers.Most = Math.Max(movers.Most, Math.Abs(change.Amount));
            }

            index.MostChanged = Math.Max(index.MostChanged, candidate.Changes.Length);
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

        _changes.RemoveAll(static change => change.Amount == 0);

        // No fact goes below zero, so an action needs at least as much of a fact as it takes.
        _needs.Clear();
        var canRun = true;
        var preconditions = action.Preconditions;
        for (var i = 0; i < preconditions.Count; i++)
        {
            canRun &= Require(_needs, preconditions[i]);
        }

        foreach (var change in _changes)
        {
            if (change.Amount < 0)
            {
                canRun &= Require(_needs, new GoapCondition(change.Fact, -change.Amount));
            }
        }

        return new Candidate(action, action.Cost, _changes.ToArray(), _needs.ToArray(), canRun);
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

    // Start and Count say where the node's conditions are in _conditions. Cost and Depth are of the actions
    // from here to the goal, Candidate the first of them and Parent the node it leads to. Path orders nodes by
    // which actions were tried first. Estimate is the least the whole plan can cost.
    private readonly record struct Node(int Start, int Count, int Cost, int Depth, int Parent, Candidate? Candidate,
        UInt128 Path, int Estimate);

    private sealed class ActionIndex
    {
        public List<Candidate> Candidates { get; } = [];

        // The actions that raise each fact, and those that lower it.
        public Dictionary<string, Movers> Raising { get; } = new();
        public Dictionary<string, Movers> Lowering { get; } = new();

        // The most facts one action changes, and no less than one.
        public int MostChanged { get; set; } = 1;

        // The plan last made for the list, returned again for as long as a decision comes to the same one.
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

        public Candidate? Find(IGoapAction<TContext> action)
        {
            foreach (var candidate in Candidates)
            {
                if (ReferenceEquals(candidate.Action, action))
                {
                    return candidate;
                }
            }

            return null;
        }

        public void Clear()
        {
            Candidates.Clear();
            Raising.Clear();
            Lowering.Clear();
            MostChanged = 1;
        }
    }

    // The actions that move a fact one way, in the order they were given. LeastCost is of the cheapest, Most
    // is how far the one that moves it furthest does.
    private sealed class Movers
    {
        public List<Candidate> Candidates { get; } = [];
        public int LeastCost { get; set; } = int.MaxValue;
        public int Most { get; set; }
    }

    private sealed class Candidate(IGoapAction<TContext> action, int cost, GoapEffect[] changes, GoapCondition[] needs,
        bool canRun)
    {
        // False when its needs can never all be met, so no plan counts on it.
        public bool CanRun => canRun;

        public IGoapAction<TContext> Action => action;
        public int Cost => cost;

        // What the action adds to each fact it changes, all its effects on that fact taken together.
        public GoapEffect[] Changes => changes;

        // One condition per fact: what all its preconditions on the fact allow, and no less than it takes.
        public GoapCondition[] Needs => needs;

        // Asked at most once per decision. Null until then.
        public bool? IsViable { get; set; }
    }
}
