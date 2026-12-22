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
    public void Order_Of_Needs_Does_Not_Matter()
    {
        var roof = Make("roof", "wall");

        Assert.Equal("wall roof house", Plan(Goal("house"), Make("house", "wall", "roof"), Make("wall"), roof));
        Assert.Equal("wall roof house", Plan(Goal("house"), Make("house", "roof", "wall"), Make("wall"), roof));
    }

    [Fact]
    public void One_Action_Serves_Several_Needs()
    {
        Assert.Equal("table arm shell stairs", Plan(Goal("stairs"),
            Make("stairs", "shell", "pickaxe", "armed"),
            Make("shell", "armed"),
            new TestAction("arm", [("table", 1)], [("armed", 1)]),
            new TestAction("table", [], [("table", 1), ("pickaxe", 1)])));
    }

    [Fact]
    public void Limited_Stock_Is_Not_Spent_Twice()
    {
        _world.Set("brick", 1);

        Assert.Equal("wall roof house", Plan(Goal("house"), Make("house", "wall", "roof"),
            new TestAction("wall", [("brick", 1)], [("wall", 1), ("brick", -1)]), Make("roof", "wall")));
    }

    [Fact]
    public void Used_Up_Need_Is_Made_Again()
    {
        // The house needs the tool back after the wall used it up, and only a wall makes a new one possible.
        _world.Set("tool", 1);

        Assert.Equal("wall tool house", Plan(Goal("house"), Make("house", "wall", "tool"),
            new TestAction("wall", [("tool", 1)], [("wall", 1), ("tool", -1)]), Make("tool", "wall")));
    }

    [Fact]
    public void Many_Ways_Stay_Fast()
    {
        // Three ways to meet each of twelve needs: about half a million plans, but only 4096 sets of needs.
        var needs = Enumerable.Range(0, GoapPlanner<object?>.MaxActions - 1).Select(i => $"need{i}").ToArray();
        var ways = needs.SelectMany(need => new[] { Make(need), Make(need), Make(need) });
        var actions = ways.Append(Make("ready", needs)).ToArray();

        var plan = Resolve([Goal("ready")], actions);

        Assert.Equal(GoapPlanner<object?>.MaxActions, plan!.Actions.Count);
    }

    [Fact]
    public void Random_Plans_Are_Cheapest()
    {
        for (var seed = 0; seed < 300; seed++)
        {
            var (world, actions) = RandomProblem(new Random(seed));
            var expected = CheapestCost(world, actions);
            var plan = _planner.Resolve(null, world, [Goal("goal")], actions);

            Assert.True(expected == plan?.Cost, $"Seed {seed}: expected {expected}, got {plan?.Cost}");
            if (plan is not null)
            {
                Assert.True(CanRun(world, plan.Actions), $"Seed {seed}: the plan can't run");
            }
        }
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

    // Random problems

    private static readonly string[] Names = ["a", "b", "c", "d", "goal"];

    // Six actions that need up to two facts, some of which they use up.
    private static (WorldState World, TestAction[] Actions) RandomProblem(Random random)
    {
        var world = new WorldState();
        foreach (var name in Names[..4])
        {
            world.Set(name, random.Next(4) == 0 ? random.Next(1, 3) : 0);
        }

        var actions = new TestAction[6];
        for (var i = 0; i < actions.Length; i++)
        {
            var given = i == 0 ? "goal" : Names[random.Next(Names.Length)];
            var needs = Names[..4].OrderBy(_ => random.Next()).Take(random.Next(3)).Select(name => (name, 1f)).ToArray();
            var used = needs.Where(need => need.name != given && random.Next(3) == 0).Select(need => (need.name, -1f));
            actions[i] = new TestAction($"action{i}", needs, [(given, 1), .. used], random.Next(1, 4));
        }

        return (world, actions);
    }

    // Tries every order of actions, forward, cheapest first.
    private static int? CheapestCost(WorldState world, TestAction[] actions)
    {
        var queue = new PriorityQueue<(float[] Facts, int Count), (int Cost, int Count)>();
        var fewest = new Dictionary<string, int>();
        queue.Enqueue((Names.Select(world.Get).ToArray(), 0), (0, 0));
        while (queue.TryDequeue(out var state, out var priority))
        {
            var current = ToWorld(state.Facts);
            if (current.Get("goal") >= 1)
            {
                return priority.Cost;
            }

            var key = string.Join(" ", state.Facts);
            if (state.Count == GoapPlanner<object?>.MaxActions || (fewest.TryGetValue(key, out var count) && count <= state.Count))
            {
                continue;
            }

            fewest[key] = state.Count;
            foreach (var action in actions.Where(action => action.Preconditions.All(need => need.IsMet(current))))
            {
                // More of a fact than all actions can use changes nothing.
                var next = Apply(current, action);
                var facts = Names.Select(name => Math.Min(next.Get(name), GoapPlanner<object?>.MaxActions)).ToArray();
                queue.Enqueue((facts, state.Count + 1), (priority.Cost + action.Cost, state.Count + 1));
            }
        }

        return null;
    }

    private static bool CanRun(WorldState world, IReadOnlyList<IGoapAction<object?>> actions)
    {
        foreach (var action in actions)
        {
            if (!action.Preconditions.All(need => need.IsMet(world)))
            {
                return false;
            }

            world = Apply(world, action);
        }

        return world.Get("goal") >= 1;
    }

    private static WorldState Apply(WorldState world, IGoapAction<object?> action)
    {
        var next = ToWorld(Names.Select(world.Get).ToArray());
        foreach (var effect in action.Effects)
        {
            next.Set(effect.Fact, next.Get(effect.Fact) + effect.Amount);
        }

        return next;
    }

    private static WorldState ToWorld(float[] facts)
    {
        var world = new WorldState();
        for (var i = 0; i < facts.Length; i++)
        {
            world.Set(Names[i], facts[i]);
        }

        return world;
    }
}
