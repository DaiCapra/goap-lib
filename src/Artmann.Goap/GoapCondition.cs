namespace Artmann.Goap;

// Wants a fact to be at least Minimum and at most Maximum.
public readonly record struct GoapCondition(string Fact, int Minimum, int Maximum = int.MaxValue)
{
    public static GoapCondition AtLeast(string fact, int minimum) => new(fact, minimum);

    public static GoapCondition AtMost(string fact, int maximum) => new(fact, int.MinValue, maximum);

    public static GoapCondition Exactly(string fact, int value) => new(fact, value, value);

    public bool IsMet(WorldState world) => IsMet(world.Get(Fact));

    public bool IsMet(int value) => value >= Minimum && value <= Maximum;
}
