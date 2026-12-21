namespace Artmann.Goap;

// What is known about the world, as numbers by name. An unknown fact is 0.
public sealed class WorldState
{
    private readonly Dictionary<string, float> _facts = new();

    public IReadOnlyDictionary<string, float> Facts => _facts;

    public float Get(string fact) => _facts.GetValueOrDefault(fact);

    public int Int(string fact) => (int)MathF.Floor(Get(fact));

    public void Set(string fact, float value) => _facts[fact] = value;
}
