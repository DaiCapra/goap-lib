namespace Artmann.Goap;

// What Resolve last asked a list's actions and what it came to. With the same facts and goals a search goes the
// same way for as long as the actions give the same answers, so asking them again in the same order tells whether
// the plan still stands, without a search.
internal sealed class LastDecision<TContext>
{
    // Weak, so that it doesn't keep the caller's world.
    private readonly WeakReference<WorldState?> _world = new(null);
    private int _worldVersion;
    private GoapGoal[] _goals = [];
    private int _maxSearched;

    // Every question the decision put to an action, in order. The search fills it.
    public List<Ask<TContext>> Asks { get; } = [];

    // False until a decision was made to the end, and again once Forget is called.
    public bool IsKnown { get; private set; }

    public bool HasPlan { get; private set; }
    public bool LimitReached { get; private set; }

    public void Forget()
    {
        IsKnown = false;
        Asks.Clear();
    }

    // worldVersion is the world's when the decision began.
    public void Remember(WorldState world, int worldVersion, IReadOnlyList<GoapGoal> goals, int maxSearched,
        bool hasPlan, bool limitReached)
    {
        _world.SetTarget(world);
        _worldVersion = worldVersion;
        if (_goals.Length != goals.Count)
        {
            _goals = new GoapGoal[goals.Count];
        }

        for (var i = 0; i < _goals.Length; i++)
        {
            _goals[i] = goals[i];
        }

        _maxSearched = maxSearched;
        HasPlan = hasPlan;
        LimitReached = limitReached;
        IsKnown = true;
    }

    // True when the decision was for this world with the facts it has now, these goals and this limit.
    public bool IsFor(WorldState world, IReadOnlyList<GoapGoal> goals, int maxSearched)
    {
        if (!IsKnown || maxSearched != _maxSearched || goals.Count != _goals.Length
            || !_world.TryGetTarget(out var known) || !ReferenceEquals(known, world) || world.Version != _worldVersion)
        {
            return false;
        }

        for (var i = 0; i < _goals.Length; i++)
        {
            if (!ReferenceEquals(_goals[i], goals[i]))
            {
                return false;
            }
        }

        return true;
    }
}

internal enum AskKind
{
    // IsViable.
    Viable,

    // IsViableAtTurn, of the first action of a plan that was found and of those after it.
    FirstTurn,
    Turn,
}

internal readonly record struct Ask<TContext>(Candidate<TContext> Candidate, AskKind Kind, bool Answer);
