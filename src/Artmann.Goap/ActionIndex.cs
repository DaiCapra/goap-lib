namespace Artmann.Goap;

// What the search needs to know about a list of actions.
internal sealed class ActionIndex<TContext>
{
    // One per action in the list. An action that is in the list twice has the same candidate twice.
    private readonly List<Candidate<TContext>> _candidates = [];

    // The actions that raise each fact, and those that lower it.
    public Dictionary<string, Movers<TContext>> Raising { get; } = new();
    public Dictionary<string, Movers<TContext>> Lowering { get; } = new();

    // The most facts one action changes, and no less than one.
    public int MostChanged { get; private set; } = 1;

    // The plan last made for the list, returned again for as long as a decision comes to the same one.
    public GoapPlan<TContext>? LastPlan { get; set; }

    // The last decision Resolve made for the list.
    public LastDecision<TContext> Last { get; } = new();

    // Gets ready for a new decision. Indexes the list again only when it holds other actions than last time.
    public void Update(IReadOnlyList<IGoapAction<TContext>> actions)
    {
        if (!Holds(actions))
        {
            Fill(actions);
        }

        foreach (var candidate in _candidates)
        {
            candidate.IsViable = null;
            candidate.IsMet = false;
        }
    }

    // False when actions were added, removed or replaced since the index was made.
    private bool Holds(IReadOnlyList<IGoapAction<TContext>> actions)
    {
        if (actions.Count != _candidates.Count)
        {
            return false;
        }

        for (var i = 0; i < actions.Count; i++)
        {
            if (!ReferenceEquals(actions[i], _candidates[i].Action))
            {
                return false;
            }
        }

        return true;
    }

    private void Fill(IReadOnlyList<IGoapAction<TContext>> actions)
    {
        _candidates.Clear();
        Last.Forget();
        Raising.Clear();
        Lowering.Clear();
        MostChanged = 1;

        foreach (var action in actions)
        {
            if (action.Cost < 0)
            {
                throw new ArgumentException($"Action '{action.Id}' has a negative cost.", nameof(actions));
            }
        }

        foreach (var action in actions)
        {
            // An action that is in the list twice is one candidate, so it is asked once whether it is viable.
            var candidate = _candidates.Find(known => ReferenceEquals(known.Action, action));
            if (candidate is null)
            {
                candidate = new Candidate<TContext>(action);
                AddMoves(candidate);
            }

            _candidates.Add(candidate);
        }
    }

    private void AddMoves(Candidate<TContext> candidate)
    {
        if (!candidate.CanRun)
        {
            return;
        }

        foreach (var change in candidate.Changes)
        {
            var moversByFact = change.Amount < 0 ? Lowering : Raising;
            if (!moversByFact.TryGetValue(change.Fact, out var movers))
            {
                moversByFact[change.Fact] = movers = new Movers<TContext>();
            }

            movers.Add(candidate, change.Amount);
        }

        MostChanged = Math.Max(MostChanged, candidate.Changes.Length);
    }
}
