namespace Artmann.Goap.Tests;

// Does what its effects say.
internal sealed class TestAction(string id, GoapCondition[] needs, GoapEffect[] gives, int cost = 1,
    Func<WorldState, bool>? atTurn = null) : IGoapAction<object?>
{
    public string Id => id;
    public int Cost { get; set; } = cost;
    public IReadOnlyList<GoapCondition> Preconditions => needs;
    public IReadOnlyList<GoapEffect> Effects => gives;

    public bool Viable { get; set; } = true;

    // How many times it was asked whether it is viable.
    public int Asked { get; private set; }

    // False for an action that runs without changing anything.
    public bool Works { get; set; } = true;

    public bool IsViable(object? context, WorldState world)
    {
        Asked++;
        return Viable;
    }

    public bool IsViableAtTurn(object? context, WorldState world) => atTurn?.Invoke(world) ?? true;

    public void Execute(object? context, WorldState world)
    {
        if (!Works)
        {
            return;
        }

        foreach (var effect in gives)
        {
            world.Set(effect.Fact, world.Get(effect.Fact) + effect.Amount);
        }
    }
}
