using System.Runtime.InteropServices;

namespace Artmann.Goap;

// Searches backward from one goal after another to what is already true, for a plan cheaper than the ones found
// before in the same decision.
internal sealed class GoalSearch<TContext>
{
    private TContext _context = default!;
    private WorldState _world = new();
    private ActionIndex<TContext> _index = new();

    // Where every question to an action is written down, in order (LastDecision).
    private List<Ask<TContext>> _asks = [];

    // The goal being searched. Null between searches.
    private GoapGoal? _goal;
    private int _searched;

    // Every set of conditions the search comes to is a node, with its conditions in _conditions.
    private readonly List<Node> _nodes = [];
    private readonly List<GoapCondition> _conditions = [];

    // The nodes still to look into. The lower estimate of the whole plan's cost comes first. Then the earlier
    // choice of last action, of the action before it and so on, so that earlier actions win ties.
    private readonly PriorityQueue<int, (int Estimate, UInt128 Path, int Node)> _open = new();

    // The conditions of the node being looked into, and of the one being made from it.
    private readonly List<GoapCondition> _desired = [];
    private readonly List<GoapCondition> _before = [];

    // The cost and depth at which the search met each set of conditions.
    private readonly SeenConditions _seen = new();

    // The world as it will be at the turn of each action of a plan that was found.
    private readonly WorldState _projected = new();

    public bool IsSearching => _goal is not null;

    // True when a search since Start gave up at its limit.
    public bool LimitReached { get; private set; }

    // The cheapest plan found since Start, and the goal it is for. There is none while FoundGoal is null.
    public GoapGoal? FoundGoal { get; private set; }
    public List<IGoapAction<TContext>> FoundActions { get; } = [];
    public int FoundCost { get; private set; }

    // Gets ready for a decision, in which each goal is searched with Begin and then Continue.
    public void Start(TContext context, WorldState world, ActionIndex<TContext> index)
    {
        _context = context;
        _world = world;
        _index = index;
        _asks = index.Last.Asks;
        LimitReached = false;
        FoundCost = int.MaxValue;
    }

    // Drops the search and the plan found, and lets go of the caller's context and world.
    public void Stop()
    {
        _context = default!;
        _world = _projected;
        _goal = null;
        FoundGoal = null;
    }

    public void Begin(GoapGoal goal)
    {
        _goal = goal;
        _searched = 0;
        _nodes.Clear();
        _conditions.Clear();
        _open.Clear();
        _seen.Clear();
        _before.Clear();
        _before.Add(goal.Desired(_world));
        Push(-1, null, 0, 0, 0);
    }

    // Looks into the most promising sets of conditions of the goal until one is met by the world, which makes
    // the cheapest plan, or none is left. False when the budget ran out first.
    public bool Continue(ref int budget, int maxSearched)
    {
        while (_open.Count > 0)
        {
            if (budget <= 0)
            {
                return false;
            }

            budget--;
            var index = _open.Dequeue();
            var node = _nodes[index];
            _desired.Clear();
            _desired.AddRange(CollectionsMarshal.AsSpan(_conditions).Slice(node.Start, node.Count));

            if (AreMet(_desired))
            {
                if (!IsViableAtEveryTurn(node))
                {
                    continue;
                }

                Choose(node);
                break;
            }

            // The same set was met again, cheaper or in fewer actions, after this node was made.
            if (_seen.IsBeaten(_desired, node.Cost, node.Depth))
            {
                continue;
            }

            if (_searched++ >= maxSearched)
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
        foreach (var condition in _desired)
        {
            var value = _world.Get(condition.Fact);
            if (value < condition.Minimum)
            {
                TryMovers(_index.Raising, condition.Fact, parent, ref choice);
            }
            else if (value > condition.Maximum)
            {
                TryMovers(_index.Lowering, condition.Fact, parent, ref choice);
            }
        }

        // What is high enough now may be used up on the way, and then be made again last. What is low enough
        // may be raised on the way, also past the most allowed, and then be lowered again last.
        foreach (var condition in _desired)
        {
            var value = _world.Get(condition.Fact);
            if (condition.Minimum != int.MinValue && value >= condition.Minimum && _index.Lowering.ContainsKey(condition.Fact))
            {
                TryMovers(_index.Raising, condition.Fact, parent, ref choice);
            }

            if (condition.Maximum != int.MaxValue && value <= condition.Maximum && _index.Raising.ContainsKey(condition.Fact))
            {
                TryMovers(_index.Lowering, condition.Fact, parent, ref choice);
            }
        }
    }

    // Makes a node for each action that moves the fact. Choice counts the actions tried for the parent.
    private void TryMovers(Dictionary<string, Movers<TContext>> moversByFact, string fact, int parent, ref int choice)
    {
        if (!moversByFact.TryGetValue(fact, out var movers))
        {
            return;
        }

        var node = _nodes[parent];
        foreach (var candidate in movers.Candidates)
        {
            choice++;
            if (!candidate.IsMet)
            {
                // Already answered when Repeat asked it.
                candidate.IsMet = true;
                candidate.IsViable ??= candidate.Action.IsViable(_context, _world);
                _asks.Add(new Ask<TContext>(candidate, AskKind.Viable, candidate.IsViable.Value));
            }

            if (candidate.IsViable == false || !candidate.Regress(_desired, _before))
            {
                continue;
            }

            DropWhatStays(_before);

            // Nine bits per action, the last action of the plan in the highest.
            var path = node.Path | ((UInt128)(uint)Math.Min(choice, 511) << (119 - 9 * node.Depth));
            Push(parent, candidate, node.Cost + candidate.Cost, node.Depth + 1, path);
        }
    }

    // What holds now keeps holding when no action can move its fact out: not below a minimum when the
    // minimum asks for nothing, because no fact is taken below zero, or when no action lowers the fact, and
    // not above a maximum when no action raises it.
    private void DropWhatStays(List<GoapCondition> conditions)
    {
        for (var i = conditions.Count - 1; i >= 0; i--)
        {
            var condition = conditions[i];
            if (condition.IsMet(_world)
                && (condition.Minimum <= 0 || !_index.Lowering.ContainsKey(condition.Fact))
                && (condition.Maximum == int.MaxValue || !_index.Raising.ContainsKey(condition.Fact)))
            {
                conditions.RemoveAt(i);
            }
        }
    }

    // Makes a node of the conditions in _before, unless they can't lead to a plan that counts. A goal as
    // important as the one a plan was found for only wins with a cheaper plan. Every plan found gets a node, also
    // when another came to the same conditions, because its actions may not all be viable at their turn.
    private void Push(int parent, Candidate<TContext>? candidate, int cost, int depth, UInt128 path)
    {
        if (!Estimate(_before, out var costLeft, out var actionsLeft)
            || depth + actionsLeft > GoapPlanner<TContext>.MaxActions
            || cost + costLeft >= FoundCost
            || (!AreMet(_before) && !_seen.Add(_before, cost, depth)))
        {
            return;
        }

        var index = _nodes.Count;
        _nodes.Add(new Node(_conditions.Count, _before.Count, cost, depth, parent, candidate, path));
        _conditions.AddRange(_before);
        _open.Enqueue(index, (cost + costLeft, path, index));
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
            if (condition.IsMet(value))
            {
                continue;
            }

            var below = value < condition.Minimum;
            if (!(below ? _index.Raising : _index.Lowering).TryGetValue(condition.Fact, out var movers))
            {
                cost = actions = 0;
                return false;
            }

            // The fact takes this many actions that move it, each at the least cost of one.
            var missing = below ? (long)condition.Minimum - value : (long)value - condition.Maximum;
            var count = (int)Math.Min((missing - 1) / movers.Most + 1, GoapPlanner<TContext>.MaxActions + 1);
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

    private bool AreMet(List<GoapCondition> conditions)
    {
        foreach (var condition in conditions)
        {
            if (!condition.IsMet(_world))
            {
                return false;
            }
        }

        return true;
    }

    // Runs the node's plan in a copy of the world and asks each action at its turn.
    private bool IsViableAtEveryTurn(Node node)
    {
        _projected.CopyFrom(_world);
        var kind = AskKind.FirstTurn;
        for (; node.Candidate is not null; node = _nodes[node.Parent])
        {
            var isViable = AskAtTurn(node.Candidate);
            _asks.Add(new Ask<TContext>(node.Candidate, kind, isViable));
            kind = AskKind.Turn;
            if (!isViable)
            {
                return false;
            }
        }

        return true;
    }

    // Asks the action at its turn in _projected, and runs it there when it is viable.
    private bool AskAtTurn(Candidate<TContext> candidate)
    {
        if (!candidate.Action.IsViableAtTurn(_context, _projected))
        {
            return false;
        }

        foreach (var change in candidate.Changes)
        {
            _projected.Set(change.Fact, _projected.Get(change.Fact) + change.Amount);
        }

        return true;
    }

    // Asks the actions again what the last decision asked them, in the same order. True when every answer is the
    // same: a search would go the same way and come to the same plan. False at the first that isn't. The actions
    // asked so far keep their answers for the search that follows, which asks about their turns again.
    public bool Repeat(LastDecision<TContext> last)
    {
        foreach (var ask in last.Asks)
        {
            bool answer;
            if (ask.Kind == AskKind.Viable)
            {
                answer = ask.Candidate.Action.IsViable(_context, _world);
                ask.Candidate.IsViable = answer;
            }
            else
            {
                if (ask.Kind == AskKind.FirstTurn)
                {
                    _projected.CopyFrom(_world);
                }

                answer = AskAtTurn(ask.Candidate);
            }

            if (answer != ask.Answer)
            {
                return false;
            }
        }

        LimitReached = last.LimitReached;
        return true;
    }

    // The node's actions run from its own back to the first node's, which is the plan's last.
    private void Choose(Node node)
    {
        FoundGoal = _goal;
        FoundCost = node.Cost;
        FoundActions.Clear();
        for (; node.Candidate is not null; node = _nodes[node.Parent])
        {
            FoundActions.Add(node.Candidate.Action);
        }
    }

    // Start and Count say where the node's conditions are in _conditions. Cost and Depth are of the actions
    // from here to the goal, Candidate the first of them and Parent the node it leads to. The goal's own node has
    // neither. Path orders nodes by which actions were tried first.
    private readonly record struct Node(int Start, int Count, int Cost, int Depth, int Parent,
        Candidate<TContext>? Candidate, UInt128 Path);
}
