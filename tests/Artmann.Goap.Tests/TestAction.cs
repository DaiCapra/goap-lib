namespace Artmann.Goap.Tests;

// Needs and gives are facts, each with an amount. AtMost are facts with the most there may be of them.
internal sealed class TestAction(string id, (string Fact, int Amount)[] needs, (string Fact, int Amount)[] gives,
    int cost = 1, bool viable = true, (string Fact, int Amount)[]? atMost = null) : IGoapAction<object?>
{
    public string Id => id;
    public int Cost { get; set; } = cost;

    // How many times it was asked whether it is viable.
    public int Asked { get; private set; }

    // False for an action that runs without changing anything.
    public bool Works { get; set; } = true;

    public IReadOnlyList<GoapCondition> Preconditions { get; } =
    [
        .. needs.Select(need => GoapCondition.AtLeast(need.Fact, need.Amount)),
        .. (atMost ?? []).Select(most => GoapCondition.AtMost(most.Fact, most.Amount))
    ];

    public IReadOnlyList<GoapEffect> Effects { get; } = gives.Select(give => new GoapEffect(give.Fact, give.Amount)).ToArray();

    public bool IsViable(object? context, WorldState world)
    {
        Asked++;
        return viable;
    }

    public void Execute(object? context, WorldState world)
    {
        for (var i = 0; Works && i < Effects.Count; i++)
        {
            world.Set(Effects[i].Fact, world.Get(Effects[i].Fact) + Effects[i].Amount);
        }
    }
}
