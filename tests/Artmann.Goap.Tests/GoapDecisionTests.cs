using static Artmann.Goap.Tests.Build;

namespace Artmann.Goap.Tests;

public class GoapDecisionTests
{
    private readonly WorldState _world = new();

    [Fact]
    public void Tells_Plan()
    {
        var goals = new[] { Goal("coin"), Goal("house", weight: 2) };

        var decision = Decide(goals, HouseActions());

        Assert.Equal("house", decision.GoalId);
        Assert.Equal("wood", decision.ActionId);
        Assert.Equal(["wood", "roof", "wall", "house"], decision.PlanActionIds);
        Assert.Equal(["coin", "house"], decision.Goals.Select(goal => goal.Id));
        Assert.Equal([false, true], decision.Goals.Select(goal => goal.IsChosen));
        Assert.Same(decision.Goals[1], decision.Chosen);
        Assert.False(decision.LimitReached);
    }

    [Fact]
    public void No_Plan_Has_No_Goal_Or_Actions()
    {
        _world.Set("wood", 2);

        var decision = GoapDecision.Of<object?>(null, _world, [Goal("house")], limitReached: true);

        Assert.Null(decision.GoalId);
        Assert.Null(decision.ActionId);
        Assert.Empty(decision.PlanActionIds);
        Assert.False(Assert.Single(decision.Goals).IsChosen);
        Assert.Null(decision.Chosen);
        Assert.Equal(2, decision.Facts["wood"]);
        Assert.True(decision.LimitReached);
    }

    [Fact]
    public void Leaves_Out_Inactive_Goal()
    {
        var goals = new[] { Goal("fire") with { ActiveFact = "winter" }, Goal("house") };

        var decision = Decide(goals);

        Assert.Equal("house", Assert.Single(decision.Goals).Id);
    }

    [Fact]
    public void Status_Tells_Current_And_Target()
    {
        _world.Set("beds", 2);
        _world.Set("people", 3);
        _world.Set("wood", 5);
        var goals = new[] { Goal("beds") with { TargetFact = "people" }, Goal("wood", target: 5) };

        var decision = Decide(goals);

        Assert.Equal([2, 5], decision.Goals.Select(goal => goal.Current));
        Assert.Equal([3, 5], decision.Goals.Select(goal => goal.Target));
        Assert.Equal([false, true], decision.Goals.Select(goal => goal.IsSatisfied));
    }

    [Fact]
    public void Stays_The_Same_When_World_Changes()
    {
        _world.Set("wood", 1);
        var decision = Decide([Goal("wood", target: 3)]);

        _world.Set("wood", 9);
        _world.Set("stone", 4);

        Assert.Equal(new Dictionary<string, int> { ["wood"] = 1 }, decision.Facts);
        Assert.Equal(1, Assert.Single(decision.Goals).Current);
    }

    [Fact]
    public void Status_List_Can_Be_Reused()
    {
        var statuses = new List<GoapGoalStatus>();
        GoapGoalStatus.For(_world, [Goal("wood"), Goal("house")], statuses);
        GoapGoalStatus.For(_world, [Goal("fire")], statuses);

        Assert.Equal("fire", Assert.Single(statuses).Id);
    }

    private GoapDecision Decide(GoapGoal[] goals, params TestAction[] actions)
    {
        var planner = new GoapPlanner<object?>();
        var plan = planner.Resolve(null, _world, goals, actions);
        return GoapDecision.Of(plan, _world, goals, planner.LimitReached);
    }
}
