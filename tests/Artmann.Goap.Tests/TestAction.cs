namespace Artmann.Goap.Tests;

// Needs and gives are facts, each with an amount.
internal sealed class TestAction(string id, (string Fact, float Amount)[] needs, (string Fact, float Amount)[] gives,
    int cost = 1, bool viable = true) : IGoapAction<object?>
{
    public string Id => id;
    public int Cost => cost;
    public IReadOnlyList<GoapCondition> Preconditions { get; } = needs.Select(need => new GoapCondition(need.Fact, need.Amount)).ToArray();
    public IReadOnlyList<GoapEffect> Effects { get; } = gives.Select(give => new GoapEffect(give.Fact, give.Amount)).ToArray();

    public bool IsViable(object? context, WorldState world) => viable;

    public void Execute(object? context, WorldState world)
    {
    }
}
