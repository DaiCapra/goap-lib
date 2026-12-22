namespace Artmann.Goap;

// The actions that move a fact one way, in the order they were given.
internal sealed class Movers<TContext>
{
    public List<Candidate<TContext>> Candidates { get; } = [];

    // The cost of the cheapest.
    public int LeastCost { get; private set; } = int.MaxValue;

    // How far the one that moves the fact furthest does.
    public int Most { get; private set; }

    public void Add(Candidate<TContext> candidate, int amount)
    {
        Candidates.Add(candidate);
        LeastCost = Math.Min(LeastCost, candidate.Cost);
        Most = Math.Max(Most, Math.Abs(amount));
    }
}
