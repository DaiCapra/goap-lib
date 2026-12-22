namespace Artmann.Goap;

// What is known about the world, as whole numbers by name. An unknown fact is 0.
// Count a fact that comes in parts in a smaller unit, such as hundredths.
public sealed class WorldState
{
    private readonly Dictionary<string, int> _facts = new();

    public IReadOnlyDictionary<string, int> Facts => _facts;

    public int Get(string fact) => _facts.GetValueOrDefault(fact);

    // Goes up whenever a fact gets another value, so a look at it tells whether anything changed.
    public int Version { get; private set; }

    // A fact that was set is in Facts, also at 0.
    public void Set(string fact, int value)
    {
        if (Get(fact) != value)
        {
            Version++;
        }

        _facts[fact] = value;
    }

    internal void CopyFrom(WorldState other)
    {
        Version++;
        _facts.Clear();
        foreach (var (fact, value) in other._facts)
        {
            _facts[fact] = value;
        }
    }
}
