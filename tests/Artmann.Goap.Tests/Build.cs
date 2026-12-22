namespace Artmann.Goap.Tests;

// Short ways to write the goals and actions most tests use.
internal static class Build
{
    public static GoapGoal Goal(string fact, int target = 1, int weight = 1)
    {
        return new GoapGoal { Id = fact, Fact = fact, Target = target, Weight = weight };
    }

    // Gives one of the fact with its own name, and needs one of each of the others.
    public static TestAction Make(string fact, params string[] needs)
    {
        return new TestAction(fact, needs.Select(need => new GoapCondition(need, 1)).ToArray(), [new(fact, 1)]);
    }

    // A house needs a wall and a roof, and both need the same wood. The plan is "wood roof wall house".
    public static TestAction[] HouseActions()
    {
        return [Make("house", "wall", "roof"), Make("wall", "wood"), Make("roof", "wood"), Make("wood")];
    }
}
