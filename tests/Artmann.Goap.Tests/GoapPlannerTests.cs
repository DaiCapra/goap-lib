namespace Artmann.Goap.Tests;

public class GoapPlannerTests
{
    private readonly GoapPlanner<object?> _planner = new();
    private readonly WorldState _world = new();

    private static GoapGoal Goal(string fact, int target = 1, int weight = 1)
    {
        return new GoapGoal { Id = fact, Fact = fact, Target = target, Weight = weight };
    }

    // Gives one of the fact with its own name.
    private static TestAction Make(string fact, params string[] needs)
    {
        return new TestAction(fact, needs.Select(need => (need, 1f)).ToArray(), [(fact, 1)]);
    }

    private GoapPlan<object?>? Resolve(GoapGoal[] goals, params TestAction[] actions)
    {
        return _planner.Resolve(null, _world, goals, actions);
    }

    private string? Plan(GoapGoal goal, params TestAction[] actions)
    {
        return Resolve([goal], actions) is { } plan ? string.Join(" ", plan.Actions.Select(action => action.Id)) : null;
    }

    // Actions

    [Fact]
    public void Chains_Actions()
    {
        Assert.Equal("tool ready", Plan(Goal("ready"), Make("ready", "tool"), Make("tool")));
    }

    [Fact]
    public void Picks_Cheaper_Chain()
    {
        var plan = Resolve([Goal("ready")],
            new TestAction("expensive", [], [("ready", 1)], cost: 10),
            new TestAction("cheap", [("helper", 1)], [("ready", 1)]),
            Make("helper"));

        Assert.Equal(["helper", "cheap"], plan!.Actions.Select(action => action.Id));
        Assert.Equal(2, plan.Cost);
    }

    [Fact]
    public void First_Action_Wins_Tie()
    {
        Assert.Equal("a", Plan(Goal("ready"), new TestAction("a", [], [("ready", 1)]), new TestAction("b", [], [("ready", 1)])));
    }

    [Fact]
    public void Blocks_Impossible_Action()
    {
        Assert.Null(Plan(Goal("ready"), Make("ready", "wood")));
    }

    [Fact]
    public void Blocks_Unviable_Action()
    {
        Assert.Null(Plan(Goal("ready"), new TestAction("ready", [], [("ready", 1)], viable: false)));
    }

    [Fact]
    public void No_Plan_Without_Action()
    {
        Assert.Null(Plan(Goal("ready")));
    }

    [Fact]
    public void No_Plan_For_Loop()
    {
        Assert.Null(Plan(Goal("egg"), Make("egg", "hen"), Make("hen", "egg")));
    }

    [Fact]
    public void Repeats_Action_For_Target()
    {
        Assert.Equal("bed bed", Plan(Goal("bed", target: 2), Make("bed")));
    }

    [Fact]
    public void Counts_What_Is_There()
    {
        _world.Set("bed", 1);

        Assert.Equal("bed", Plan(Goal("bed", target: 2), Make("bed")));
    }

    [Fact]
    public void Shared_Need_Is_Met_Once()
    {
        Assert.Equal("wood roof wall house", Plan(Goal("house"),
            Make("house", "wall", "roof"), Make("wall", "wood"), Make("roof", "wood"), Make("wood")));
    }

    [Fact]
    public void Spent_Need_Keeps_Its_Place()
    {
        // The trade gives one coin and needs two, so coins stay ahead of the permit.
        Assert.Equal("permit coin coin trade", Plan(Goal("coin", target: 3),
            new TestAction("trade", [("coin", 2), ("permit", 1)], [("coin", 3)]),
            new TestAction("coin", [("open", 1)], [("coin", 1)]),
            new TestAction("permit", [], [("permit", 1), ("open", 1)])));
    }

    [Fact]
    public void Longest_Plan_Is_Found()
    {
        Assert.NotNull(Plan(Goal("step", target: GoapPlanner<object?>.MaxActions), Make("step")));
        Assert.Null(Plan(Goal("step", target: GoapPlanner<object?>.MaxActions + 1), Make("step")));
    }

    [Fact]
    public void New_List_Replaces_Actions()
    {
        Assert.Equal("ready", Plan(Goal("ready"), Make("ready")));
        Assert.Null(Plan(Goal("ready"), Make("other")));
    }

    // Goals

    [Fact]
    public void Higher_Priority_Goal_Wins()
    {
        Assert.Equal("power", Resolve([Goal("food"), Goal("power", weight: 5), Goal("fun")],
            Make("food"), Make("power"), Make("fun"))!.Goal.Id);
    }

    [Fact]
    public void Cheaper_Goal_Wins_Tie()
    {
        Assert.Equal("food", Resolve([Goal("power"), Goal("food")], Make("power", "fuel"), Make("fuel"), Make("food"))!.Goal.Id);
    }

    [Fact]
    public void Blocked_Goal_Is_Skipped()
    {
        Assert.Equal("food", Resolve([Goal("power", weight: 5), Goal("food")], Make("food"))!.Goal.Id);
    }

    [Fact]
    public void Met_Goal_Is_Skipped()
    {
        _world.Set("fed", 1);

        Assert.Equal("ready", Resolve([Goal("fed", weight: 10), Goal("ready")], Make("fed"), Make("ready"))!.Goal.Id);
    }

    [Fact]
    public void Inactive_Goal_Is_Skipped()
    {
        var gated = Goal("gated", weight: 10) with { ActiveFact = "mode" };

        Assert.Equal("ready", Resolve([gated, Goal("ready")], Make("gated"), Make("ready"))!.Goal.Id);
    }

    // Garbage

    [Fact]
    public void Search_Allocates_Nothing()
    {
        GoapGoal[] goals = [Goal("ready")];
        IGoapAction<object?>[] actions = [Make("ready", "tool", "wood"), Make("tool", "ore"), Make("ore")];

        for (var i = 0; i < 1000; i++)
        {
            Assert.Null(_planner.Resolve(null, _world, goals, actions));
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1000; i++)
        {
            _planner.Resolve(null, _world, goals, actions);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }
}
