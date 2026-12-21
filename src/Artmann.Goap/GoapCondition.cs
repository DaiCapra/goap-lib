namespace Artmann.Goap;

public readonly record struct GoapCondition(string Fact, float Minimum)
{
    public bool IsMet(WorldState world) => world.Get(Fact) >= Minimum;
}
