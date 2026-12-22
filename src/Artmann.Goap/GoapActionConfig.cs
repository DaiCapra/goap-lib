namespace Artmann.Goap;

// Collects what an action needs and gives.
public sealed class GoapActionConfig
{
    private readonly List<GoapCondition> _preconditions = [];
    private readonly List<GoapEffect> _effects = [];

    public IReadOnlyList<GoapCondition> Preconditions => _preconditions;
    public IReadOnlyList<GoapEffect> Effects => _effects;

    public void Requires(string fact, int minimum)
    {
        _preconditions.Add(GoapCondition.AtLeast(fact, minimum));
    }

    public void RequiresAtMost(string fact, int maximum)
    {
        _preconditions.Add(GoapCondition.AtMost(fact, maximum));
    }

    public void RequiresExactly(string fact, int value)
    {
        _preconditions.Add(GoapCondition.Exactly(fact, value));
    }

    public void EffectsFact(string fact, int amount)
    {
        _effects.Add(new GoapEffect(fact, amount));
    }
}
