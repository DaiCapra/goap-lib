using static Artmann.Goap.Tests.Build;

namespace Artmann.Goap.Tests;

public class GoapPlanTests
{
    private readonly WorldState _world = new();

    private GoapPlan<object?> Resolve(GoapGoal goal, params TestAction[] actions)
    {
        return new GoapPlanner<object?>().Resolve(null, _world, [goal], actions)!;
    }

    [Fact]
    public void Plan_Holds_While_It_Can_Run()
    {
        var wall = new TestAction("wall", [new("brick", 1)], [new("wall", 1), new("brick", -1)]);
        var plan = Resolve(Goal("house"), Make("house", "wall"), wall, Make("brick"));

        Assert.Equal(["brick", "wall", "house"], plan.Actions.Select(action => action.Id));
        Assert.True(plan.Holds(null, _world));
        Assert.False(plan.Holds(null, _world, next: 1));

        _world.Set("brick", 1);

        Assert.True(plan.Holds(null, _world, next: 1));

        _world.Set("house", 1);

        Assert.True(plan.Holds(null, _world, next: 3));
    }

    [Fact]
    public void Plan_Fails_When_Action_Stops_Being_Viable()
    {
        var ready = Make("ready");
        var plan = Resolve(Goal("ready"), ready);
        ready.Viable = false;

        Assert.False(plan.Holds(null, _world));
    }

    [Fact]
    public void Plan_Fails_When_Next_Action_Is_Not_Viable_At_Its_Turn()
    {
        var open = true;
        var ready = new TestAction("ready", [new("tool", 1)], [new("ready", 1)], atTurn: _ => open);
        var plan = Resolve(Goal("ready"), ready, Make("tool"));
        open = false;

        Assert.True(plan.Holds(null, _world));
        Assert.False(plan.Holds(null, _world, next: 1));
    }

    [Fact]
    public void Plan_Fails_When_Goal_Asks_For_More()
    {
        _world.Set("sleepers", 1);
        var plan = Resolve(Goal("bed") with { TargetFact = "sleepers" }, Make("bed"));

        Assert.True(plan.Holds(null, _world));

        _world.Set("sleepers", 2);

        Assert.False(plan.Holds(null, _world));
    }
}
