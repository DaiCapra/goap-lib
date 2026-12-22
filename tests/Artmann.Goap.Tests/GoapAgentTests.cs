namespace Artmann.Goap.Tests;

public class GoapAgentTests
{
    private readonly GoapPlanner<object?> _planner = new();
    private readonly WorldState _world = new();

    private static GoapGoal Goal(string fact, int target = 1) => new() { Id = fact, Fact = fact, Target = target };

    private static TestAction Make(string fact, params string[] needs)
    {
        return new TestAction(fact, needs.Select(need => (need, 1)).ToArray(), [(fact, 1)]);
    }

    private GoapAgent<object?> Agent(GoapGoal goal, params TestAction[] actions) => new(_planner, [goal], actions);

    private string Run(GoapAgent<object?> agent, int steps = 20)
    {
        var ran = new List<string>();
        for (var i = 0; i < steps; i++)
        {
            if (agent.Step(null, _world) is { } action)
            {
                ran.Add(action.Id);
            }
        }

        return string.Join(" ", ran);
    }

    [Fact]
    public void Runs_Plan_One_Action_Per_Step()
    {
        var agent = Agent(Goal("house"), Make("house", "wall"), Make("wall"));

        Assert.Equal("wall", agent.Step(null, _world)!.Id);
        Assert.Equal(1, agent.Next);
        Assert.Equal("house", agent.Step(null, _world)!.Id);
        Assert.Equal(1, _world.Get("house"));
        Assert.Null(agent.Step(null, _world));
        Assert.Null(agent.Plan);
    }

    [Fact]
    public void Decides_Again_When_Plan_Stops_Holding()
    {
        var agent = Agent(Goal("house"), Make("house", "wall"), Make("wall"));
        agent.Step(null, _world);
        _world.Set("wall", 0);

        Assert.Equal("wall house", Run(agent));
    }

    [Fact]
    public void Decides_Again_When_Action_Did_Nothing()
    {
        var wall = Make("wall");
        wall.Works = false;
        var agent = Agent(Goal("house"), Make("house", "wall"), wall);

        Assert.Equal("wall", agent.Step(null, _world)!.Id);

        wall.Works = true;

        Assert.Equal("wall house", Run(agent));
    }

    [Fact]
    public void Goes_On_To_The_Next_Goal()
    {
        var agent = new GoapAgent<object?>(_planner, [Goal("food"), Goal("bed")], [Make("bed"), Make("food")]);

        Assert.Equal("food bed", Run(agent));
    }

    [Fact]
    public void More_Important_Goal_Interrupts()
    {
        var urgent = new GoapGoal { Id = "safe", Fact = "safe", Weight = 5, ActiveFact = "alarm" };
        var agent = new GoapAgent<object?>(_planner, [Goal("house"), urgent], [Make("house", "wall"), Make("wall"), Make("safe")]);
        agent.Step(null, _world);
        _world.Set("alarm", 1);

        Assert.Equal("safe house", Run(agent));
    }

    [Fact]
    public void Blocked_Goal_Does_Not_Interrupt()
    {
        // Nothing makes the agent safe, so the plan for the house is kept and not decided on again.
        var urgent = new GoapGoal { Id = "safe", Fact = "safe", Weight = 5 };
        var agent = new GoapAgent<object?>(_planner, [Goal("house"), urgent], [Make("house", "wall"), Make("wall")]);
        agent.Step(null, _world);
        var decision = _planner.Decision;

        Assert.Equal("house", agent.Step(null, _world)!.Id);
        Assert.Equal(decision, _planner.Decision);
    }

    [Fact]
    public void Dropped_Plan_Is_Decided_Anew()
    {
        // The agent can't tell that the blocked goal got a plan.
        var urgent = new GoapGoal { Id = "safe", Fact = "safe", Weight = 5 };
        var actions = new List<IGoapAction<object?>> { Make("house", "wall"), Make("wall") };
        var agent = new GoapAgent<object?>(_planner, [Goal("house"), urgent], actions);
        agent.Step(null, _world);
        actions.Add(Make("safe"));
        agent.Drop();

        Assert.Equal("safe house", Run(agent));
    }

    [Fact]
    public void Budget_Spreads_Deciding_Over_Steps()
    {
        var agent = Agent(Goal("house"), Make("house", "wall", "roof"), Make("wall", "wood"), Make("roof", "wood"), Make("wood"));
        agent.Budget = 1;

        Assert.Null(agent.Step(null, _world));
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
        var built = new List<string>();
        var cooked = new List<string>();
        for (var i = 0; i < 20; i++)
        {
            if (builder.Step(null, _world) is { } building)
            {
                built.Add(building.Id);
            }

            if (cook.Step(null, _world) is { } cooking)
            {
                cooked.Add(cooking.Id);
            }
        }

        Assert.Equal(["wall", "house"], built);
        Assert.Equal(["fire", "meal"], cooked);
    }

    [Fact]
    public void Dropped_Agent_Frees_The_Planner()
    {
        var gone = Agent(Goal("house"), Make("house", "wall", "roof"), Make("wall", "wood"), Make("roof", "wood"), Make("wood"));
        var other = Agent(Goal("meal"), Make("meal"));
        gone.Budget = other.Budget = 1;
        gone.Step(null, _world);

        Assert.Null(other.Step(null, _world));

        gone.Drop();

        Assert.Equal("meal", Run(other));
    }

    [Fact]
    public void Same_Plans_Allocate_Nothing()
    {
        var agent = Agent(Goal("house"), Make("house", "wall"), Make("wall"));
        for (var i = 0; i < 1000; i++)
        {
            Cycle(agent);
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1000; i++)
        {
            Cycle(agent);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
    }

    // Builds the house and tears it down again.
    private void Cycle(GoapAgent<object?> agent)
    {
        agent.Step(null, _world);
        agent.Step(null, _world);
        agent.Step(null, _world);
        _world.Set("house", 0);
        _world.Set("wall", 0);
    }
}
