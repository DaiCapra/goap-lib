using static Artmann.Goap.Tests.Build;

namespace Artmann.Goap.Tests;

public class GoapAgentTests
{
    private readonly GoapPlanner<object?> _planner = new();
    private readonly WorldState _world = new();

    private GoapAgent<object?> Agent(GoapGoal goal, params TestAction[] actions) => Agent([goal], actions);

    private GoapAgent<object?> Agent(GoapGoal[] goals, params TestAction[] actions) => new(_planner, goals, actions);

    // The id of the action it ran. Null when it ran none.
    private string? Step(GoapAgent<object?> agent) => agent.Step(null, _world)?.Id;

    // The ids of the actions it ran, leaving out the steps that ran none.
    private string Run(GoapAgent<object?> agent, int steps = 20)
    {
        return string.Join(" ", Enumerable.Range(0, steps).Select(_ => Step(agent)).OfType<string>());
    }

    [Fact]
    public void Runs_Plan_One_Action_Per_Step()
    {
        var agent = Agent(Goal("house"), Make("house", "wall"), Make("wall"));

        Assert.Equal("wall", Step(agent));
        Assert.Equal(1, agent.Next);
        Assert.Equal("house", Step(agent));
        Assert.Equal(1, _world.Get("house"));
        Assert.Null(Step(agent));
        Assert.Null(agent.Plan);
    }

    [Fact]
    public void Decides_Again_When_Plan_Stops_Holding()
    {
        var agent = Agent(Goal("house"), Make("house", "wall"), Make("wall"));
        Step(agent);
        _world.Set("wall", 0);

        Assert.Equal("wall house", Run(agent));
    }

    [Fact]
    public void Decides_Again_When_Action_Did_Nothing()
    {
        var wall = Make("wall");
        wall.Works = false;
        var agent = Agent(Goal("house"), Make("house", "wall"), wall);

        Assert.Equal("wall", Step(agent));

        wall.Works = true;

        Assert.Equal("wall house", Run(agent));
    }

    [Fact]
    public void Goes_On_To_The_Next_Goal()
    {
        var agent = Agent([Goal("food"), Goal("bed")], Make("bed"), Make("food"));

        Assert.Equal("food bed", Run(agent));
    }

    [Fact]
    public void More_Important_Goal_Interrupts()
    {
        var urgent = Goal("safe", weight: 5) with { ActiveFact = "alarm" };
        var agent = Agent([Goal("house"), urgent], Make("house", "wall"), Make("wall"), Make("safe"));
        Step(agent);
        _world.Set("alarm", 1);

        Assert.Equal("safe house", Run(agent));
    }

    [Fact]
    public void Blocked_Goal_Does_Not_Interrupt()
    {
        // Nothing makes the agent safe, so the plan for the house is kept and not decided on again.
        var urgent = Goal("safe", weight: 5);
        var agent = Agent([Goal("house"), urgent], Make("house", "wall"), Make("wall"));
        Step(agent);
        var decision = _planner.Decision;

        Assert.Equal("house", Step(agent));
        Assert.Equal(decision, _planner.Decision);
    }

    [Fact]
    public void Dropped_Plan_Is_Decided_Anew()
    {
        // The agent can't tell that the blocked goal got a plan.
        var urgent = Goal("safe", weight: 5);
        var actions = new List<IGoapAction<object?>> { Make("house", "wall"), Make("wall") };
        var agent = new GoapAgent<object?>(_planner, [Goal("house"), urgent], actions);
        Step(agent);
        actions.Add(Make("safe"));
        agent.Drop();

        Assert.Equal("safe house", Run(agent));
    }

    [Fact]
    public void Following_A_Plan_Takes_One_Search()
    {
        var agent = Agent(Goal("house"), HouseActions());

        Assert.Equal("wood roof wall house", Run(agent, steps: 4));
        Assert.Equal(1, _planner.Decision);
    }

    [Fact]
    public void Nothing_To_Do_Is_Not_Searched_Again()
    {
        var agent = Agent(Goal("house"), Make("house", "wall"));

        Assert.Equal("", Run(agent));
        Assert.Equal(1, _planner.Decision);

        _world.Set("weather", 3);

        Assert.Equal("", Run(agent));
        Assert.Equal(1, _planner.Decision);

        _world.Set("wall", 1);

        Assert.Equal("house", Run(agent));
    }

    [Fact]
    public void Change_It_Does_Not_Use_Is_Not_Searched()
    {
        var agent = Agent(Goal("house"), Make("house", "wall"), Make("wall"));
        Step(agent);
        _world.Set("weather", 3);

        Assert.Equal("house", Step(agent));
        Assert.Equal(1, _planner.Decision);
    }

    [Fact]
    public void Plan_Is_Replaced_When_The_World_Helps()
    {
        var agent = Agent(Goal("house"), HouseActions());

        Assert.Equal("wood", Step(agent));

        // Somebody else lays the roof.
        _world.Set("roof", 1);

        Assert.Equal("wall house", Run(agent));
        Assert.Equal(1, _world.Get("roof"));
    }

    [Fact]
    public void Decides_Again_When_Next_Action_Stops_Being_Viable()
    {
        var wall = Make("wall");
        var agent = Agent(Goal("house"), Make("house", "wall"), wall, new TestAction("fence", [], [new("wall", 1)], cost: 2));
        Step(agent);
        _world.Set("wall", 0);
        Assert.Equal("wall", Step(agent));
        _world.Set("wall", 0);
        wall.Viable = false;

        Assert.Equal("fence house", Run(agent));
    }

    [Fact]
    public void Budget_Spreads_Deciding_Over_Steps()
    {
        var agent = Agent(Goal("house"), HouseActions());
        agent.Budget = 1;

        Assert.Null(Step(agent));
        Assert.True(agent.IsDeciding);
        Assert.Equal("wood roof wall house", Run(agent));
        Assert.False(agent.IsDeciding);
    }

    [Fact]
    public void Agents_Share_A_Planner()
    {
        var builder = Agent(Goal("house"), Make("house", "wall"), Make("wall"));
        var cook = Agent(Goal("meal"), Make("meal", "fire"), Make("fire"));
        builder.Budget = cook.Budget = 1;
        var built = new List<string?>();
        var cooked = new List<string?>();
        for (var i = 0; i < 20; i++)
        {
            built.Add(Step(builder));
            cooked.Add(Step(cook));
        }

        Assert.Equal(["wall", "house"], built.OfType<string>());
        Assert.Equal(["fire", "meal"], cooked.OfType<string>());
    }

    [Fact]
    public void Dropped_Agent_Frees_The_Planner()
    {
        var gone = Agent(Goal("house"), HouseActions());
        var other = Agent(Goal("meal"), Make("meal"));
        gone.Budget = other.Budget = 1;
        Step(gone);

        Assert.Null(Step(other));

        gone.Drop();

        Assert.Equal("meal", Run(other));
    }

    [Fact]
    public void Same_Plans_Allocate_Nothing()
    {
        var agent = Agent(Goal("house"), Make("house", "wall"), Make("wall"));

        // Builds the house and tears it down again.
        Assert.Equal(0, Allocated.By(() =>
        {
            Step(agent);
            Step(agent);
            Step(agent);
            _world.Set("house", 0);
            _world.Set("wall", 0);
        }));
    }
}
