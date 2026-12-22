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
        return new TestAction(fact, needs.Select(need => (need, 1)).ToArray(), [(fact, 1)]);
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
    public void Nothing_Is_Taken_Below_Zero()
    {
        // The key costs a coin that nothing says it needs.
        TestAction[] actions =
        [
            new TestAction("trade", [("key", 1)], [("coin", 1)]),
            new TestAction("key", [], [("key", 1), ("coin", -1)])
        ];

        Assert.Null(Plan(Goal("coin", target: 2), actions));

        _world.Set("coin", 1);

        Assert.Equal("key trade trade", Plan(Goal("coin", target: 2), actions));
    }

    [Fact]
    public void Taking_More_Than_Needed_Counts()
    {
        // The key says it needs one coin and takes two.
        TestAction[] actions =
        [
            new TestAction("trade", [("key", 1)], [("coin", 2)]),
            new TestAction("key", [("coin", 1)], [("key", 1), ("coin", -2)])
        ];
        _world.Set("coin", 1);

        Assert.Null(Plan(Goal("coin", target: 3), actions));

        _world.Set("coin", 2);

        Assert.Equal("key trade trade", Plan(Goal("coin", target: 3), actions));
    }

    [Fact]
    public void Debt_Is_Paid_First()
    {
        _world.Set("coin", -3);

        Assert.Equal("coin coin coin coin", Plan(Goal("coin"), Make("coin")));
    }

    [Fact]
    public void Effects_On_One_Fact_Add_Up()
    {
        Assert.Null(Plan(Goal("coin"), new TestAction("swap", [], [("coin", 1), ("coin", -1)])));
        Assert.Null(Plan(Goal("coin"), new TestAction("swap", [], [("coin", -1), ("coin", 1)])));
        Assert.Equal("gain", Plan(Goal("coin"), new TestAction("gain", [], [("coin", -1), ("coin", 2)])));
    }

    [Fact]
    public void Too_Much_Is_Lowered()
    {
        _world.Set("danger", 2);

        Assert.Equal("flee flee rest", Plan(Goal("rested"),
            new TestAction("rest", [], [("rested", 1)], atMost: [("danger", 0)]),
            new TestAction("flee", [], [("danger", -1)])));
    }

    [Fact]
    public void Too_Much_Made_On_The_Way_Is_Lowered()
    {
        // The fire that cooks the meal has to be out before the meal is eaten.
        Assert.Equal("fire cook douse eat", Plan(Goal("fed"),
            new TestAction("eat", [("meal", 1)], [("fed", 1)], atMost: [("fire", 0)]),
            new TestAction("cook", [("fire", 1)], [("meal", 1)]),
            new TestAction("fire", [], [("fire", 1)]),
            new TestAction("douse", [], [("fire", -1)])));
    }

    [Fact]
    public void No_Plan_When_Too_Much_Stays()
    {
        _world.Set("danger", 1);

        Assert.Null(Plan(Goal("rested"), new TestAction("rest", [], [("rested", 1)], atMost: [("danger", 0)])));
    }

    [Fact]
    public void Needs_Nothing_Can_Meet_Block_The_Action()
    {
        Assert.Null(Plan(Goal("ready"), new TestAction("ready", [("tool", 2)], [("ready", 1)], atMost: [("tool", 1)]), Make("tool")));
    }

    [Fact]
    public void Exact_Need_Is_Met()
    {
        var exact = new ExactAction("ready", GoapCondition.Exactly("step", 2));

        Assert.Equal("step step ready", string.Join(" ", _planner.Resolve(null, _world, [Goal("ready")],
            [exact, Make("step")])!.Actions.Select(action => action.Id)));

        _world.Set("step", 3);

        Assert.Null(_planner.Resolve(null, _world, [Goal("ready")], [exact, Make("step")]));
    }

    private sealed class ExactAction(string fact, GoapCondition need) : IGoapAction<object?>
    {
        public string Id => fact;
        public IReadOnlyList<GoapCondition> Preconditions { get; } = [need];
        public IReadOnlyList<GoapEffect> Effects { get; } = [new GoapEffect(fact, 1)];

        public bool IsViable(object? context, WorldState world) => true;

        public void Execute(object? context, WorldState world)
        {
        }
    }

    [Fact]
    public void Action_Listed_Twice_Is_Asked_Once()
    {
        var ready = Make("ready");

        Assert.Equal("ready", Plan(Goal("ready"), ready, ready));
        Assert.Equal(1, ready.Asked);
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
        _planner.MaxSearched = int.MaxValue;
        for (var seed = 0; seed < 1000; seed++)
        {
            var (world, actions, target) = RandomProblem(new Random(seed));
            GoapGoal[] goals = [Goal("goal", target)];
            if (goals[0].Desired(world).IsMet(world))
            {
                continue;
            }

            var expected = CheapestCost(world, actions, target);
            var plan = _planner.Resolve(null, world, goals, actions);

            Assert.True(expected == plan?.Cost, $"Seed {seed}: expected {expected}, got {plan?.Cost}");
            if (plan is not null)
            {
                Assert.True(CanRun(world, plan.Actions, target), $"Seed {seed}: the plan can't run");
                Assert.True(plan.Cost == plan.Actions.Sum(action => action.Cost), $"Seed {seed}: the cost is wrong");
            }

            // A little at a time comes to the same plan.
            _planner.Begin(null, world, goals, actions);
            while (!_planner.Continue(3))
            {
            }

            Assert.True(ReferenceEquals(plan, _planner.Plan), $"Seed {seed}: another plan in parts");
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

    [Fact]
    public void Edited_List_Replaces_Actions()
    {
        var actions = new List<IGoapAction<object?>> { Make("other") };
        GoapGoal[] goals = [Goal("ready")];

        Assert.Null(_planner.Resolve(null, _world, goals, actions));

        actions.Add(Make("ready"));

        Assert.NotNull(_planner.Resolve(null, _world, goals, actions));

        actions[1] = Make("other");

        Assert.Null(_planner.Resolve(null, _world, goals, actions));
    }

    [Fact]
    public void Negative_Cost_Is_Refused()
    {
        Assert.Throws<ArgumentException>(() => Plan(Goal("ready"), new TestAction("ready", [], [("ready", 1)], cost: -1)));
    }

    [Fact]
    public void Changed_Action_Counts_Once_Invalidated()
    {
        var cheap = new TestAction("cheap", [], [("ready", 1)]);
        IGoapAction<object?>[] actions = [cheap, new TestAction("other", [], [("ready", 1)], cost: 2)];
        GoapGoal[] goals = [Goal("ready")];

        Assert.Equal("cheap", _planner.Resolve(null, _world, goals, actions)!.Actions[0].Id);

        cheap.Cost = 3;

        Assert.Equal("cheap", _planner.Resolve(null, _world, goals, actions)!.Actions[0].Id);

        _planner.Invalidate(actions);

        Assert.Equal("other", _planner.Resolve(null, _world, goals, actions)!.Actions[0].Id);
    }

    // Budget

    [Fact]
    public void Decision_Is_Made_In_Parts()
    {
        GoapGoal[] goals = [Goal("house")];
        IGoapAction<object?>[] actions = [Make("house", "wall", "roof"), Make("wall", "wood"), Make("roof", "wood"), Make("wood")];
        var expected = _planner.Resolve(null, _world, goals, actions);

        _planner.Begin(null, _world, goals, actions);
        var parts = 1;
        while (!_planner.Continue(1))
        {
            Assert.Null(_planner.Plan);
            parts++;
        }

        Assert.True(parts > 1);
        Assert.Same(expected, _planner.Plan);
        Assert.True(_planner.Continue(1));
    }

    [Fact]
    public void Decision_Is_For_The_World_It_Began_In()
    {
        GoapGoal[] goals = [Goal("bed", target: 2)];
        IGoapAction<object?>[] actions = [Make("bed")];

        _planner.Begin(null, _world, goals, actions);
        _world.Set("bed", 1);
        while (!_planner.Continue(1))
        {
        }

        Assert.Equal(2, _planner.Plan!.Actions.Count);
    }

    [Fact]
    public void New_Decision_Drops_The_One_Begun()
    {
        IGoapAction<object?>[] actions = [Make("house", "wall"), Make("wall"), Make("food")];

        _planner.Begin(null, _world, [Goal("house")], actions);
        _planner.Continue(1);

        Assert.Equal("food", _planner.Resolve(null, _world, [Goal("food")], actions)!.Goal.Id);
        Assert.True(_planner.Continue(1));
        Assert.Equal("food", _planner.Plan!.Goal.Id);
    }

    [Fact]
    public void Search_Gives_Up_At_Limit()
    {
        GoapGoal[] goals = [Goal("house", weight: 5), Goal("food")];
        IGoapAction<object?>[] actions = [Make("house", "wall", "roof"), Make("wall", "wood"), Make("roof", "wood"), Make("wood"), Make("food")];

        _planner.MaxSearched = 2;

        Assert.Equal("food", _planner.Resolve(null, _world, goals, actions)!.Goal.Id);
        Assert.True(_planner.LimitReached);

        _planner.MaxSearched = GoapPlanner<object?>.DefaultMaxSearched;

        Assert.Equal("house", _planner.Resolve(null, _world, goals, actions)!.Goal.Id);
        Assert.False(_planner.LimitReached);
    }

    // Plans

    [Fact]
    public void Plan_Holds_While_It_Can_Run()
    {
        var wall = new TestAction("wall", [("brick", 1)], [("wall", 1), ("brick", -1)]);
        var plan = Resolve([Goal("house")], Make("house", "wall"), wall, Make("brick"))!;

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
        var plan = _planner.Resolve(null, _world, [Goal("ready")], [new Fickle()])!;

        Assert.False(plan.Holds(null, _world));
    }

    [Fact]
    public void Plan_Fails_When_Goal_Asks_For_More()
    {
        var goal = Goal("bed") with { TargetFact = "sleepers" };
        _world.Set("sleepers", 1);
        var plan = Resolve([goal], Make("bed"))!;

        Assert.True(plan.Holds(null, _world));

        _world.Set("sleepers", 2);

        Assert.False(plan.Holds(null, _world));
    }

    // Viable once.
    private sealed class Fickle : IGoapAction<object?>
    {
        private bool _asked;

        public string Id => "ready";
        public IReadOnlyList<GoapCondition> Preconditions { get; } = [];
        public IReadOnlyList<GoapEffect> Effects { get; } = [new GoapEffect("ready", 1)];

        public bool IsViable(object? context, WorldState world) => !_asked && (_asked = true);

        public void Execute(object? context, WorldState world)
        {
        }
    }

    // Goals

    [Fact]
    public void Higher_Priority_Goal_Wins()
    {
        Assert.Equal("power", Resolve([Goal("food"), Goal("power", weight: 5), Goal("fun")],
            Make("food"), Make("power"), Make("fun"))!.Goal.Id);
    }

    [Fact]
    public void Less_Important_Goal_Is_Not_Searched()
    {
        var wall = Make("wall");

        Assert.Equal("power", Resolve([Goal("house"), Goal("power", weight: 5)], Make("house", "wall"), wall, Make("power"))!.Goal.Id);
        Assert.Equal(0, wall.Asked);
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
    public void Search_Without_Plan_Allocates_Nothing()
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

    [Fact]
    public void Same_Plan_Allocates_Nothing()
    {
        // Two agents with their own actions share the planner, and the first has two goals with a plan.
        GoapGoal[] goals = [Goal("house"), Goal("food")];
        IGoapAction<object?>[] actions = [Make("house", "wall"), Make("wall"), Make("food")];
        GoapGoal[] otherGoals = [Goal("bed")];
        IGoapAction<object?>[] otherActions = [Make("bed", "wood"), Make("wood")];

        for (var i = 0; i < 1000; i++)
        {
            Assert.NotNull(_planner.Resolve(null, _world, goals, actions));
            Assert.NotNull(_planner.Resolve(null, _world, otherGoals, otherActions));
        }

        var plan = _planner.Resolve(null, _world, goals, actions);
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1000; i++)
        {
            _planner.Resolve(null, _world, goals, actions);
            _planner.Resolve(null, _world, otherGoals, otherActions);
        }

        var allocated = GC.GetAllocatedBytesForCurrentThread() - before;

        Assert.Equal(0, allocated);
        Assert.Same(plan, _planner.Resolve(null, _world, goals, actions));
    }

    [Fact]
    public void Parts_Allocate_Nothing()
    {
        GoapGoal[] goals = [Goal("house")];
        IGoapAction<object?>[] actions = [Make("house", "wall"), Make("wall")];
        _world.Set("mood", 1);

        for (var i = 0; i < 1000; i++)
        {
            InParts(goals, actions);
        }

        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var i = 0; i < 1000; i++)
        {
            InParts(goals, actions);
        }

        Assert.Equal(0, GC.GetAllocatedBytesForCurrentThread() - before);
        Assert.NotNull(_planner.Plan);
    }

    private void InParts(GoapGoal[] goals, IGoapAction<object?>[] actions)
    {
        _planner.Begin(null, _world, goals, actions);
        while (!_planner.Continue(1))
        {
        }
    }

    [Fact]
    public void Changed_Plan_Is_A_New_Plan()
    {
        GoapGoal[] goals = [Goal("bed", target: 2)];
        IGoapAction<object?>[] actions = [Make("bed")];

        var first = _planner.Resolve(null, _world, goals, actions);
        _world.Set("bed", 1);
        var second = _planner.Resolve(null, _world, goals, actions);

        Assert.Equal(2, first!.Actions.Count);
        Assert.Single(second!.Actions);
    }

    // Random problems

    private static readonly string[] Names = ["a", "b", "c", "d", "goal"];
    private static readonly int[] Gains = [1, 1, 2, 3];
    private static readonly int[] Losses = [-1, -1, -2];

    // Up to seven actions that give one or two facts, need up to two and use up some, needed or not. Some facts
    // start below zero, some actions cost nothing, some change a fact twice and some want at most so much of one.
    private static (WorldState World, TestAction[] Actions, int Target) RandomProblem(Random random)
    {
        var world = new WorldState();
        foreach (var name in Names[..4])
        {
            world.Set(name, random.Next(3) == 0 ? random.Next(-2, 4) : 0);
        }

        var actions = new TestAction[random.Next(3, 8)];
        for (var i = 0; i < actions.Length; i++)
        {
            var gives = new List<(string, int)> { (i == 0 ? "goal" : Names[random.Next(Names.Length)], Gains[random.Next(Gains.Length)]) };
            if (random.Next(4) == 0)
            {
                gives.Add((Names[random.Next(Names.Length)], Gains[random.Next(Gains.Length)]));
            }

            gives.AddRange(Names.Where(_ => random.Next(5) == 0).Select(name => (name, Losses[random.Next(Losses.Length)])));
            var needs = Names.OrderBy(_ => random.Next()).Take(random.Next(3)).Select(name => (name, random.Next(4))).ToArray();
            var atMost = Names[..4].Where(_ => random.Next(6) == 0).Select(name => (name, random.Next(3))).ToArray();
            actions[i] = new TestAction($"action{i}", needs, gives.ToArray(), random.Next(4), atMost: atMost);
        }

        return (world, actions, random.Next(1, 4));
    }

    // Tries every order of actions, forward, cheapest first.
    private static int? CheapestCost(WorldState world, TestAction[] actions, int target)
    {
        var queue = new PriorityQueue<(WorldState World, int Count), (int Cost, int Count)>();
        var fewest = new Dictionary<string, int>();
        queue.Enqueue((world, 0), (0, 0));
        while (queue.TryDequeue(out var state, out var priority))
        {
            var current = state.World;
            if (current.Get("goal") >= target)
            {
                return priority.Cost;
            }

            var key = string.Join(" ", Names.Select(current.Get));
            if (state.Count == GoapPlanner<object?>.MaxActions || (fewest.TryGetValue(key, out var count) && count <= state.Count))
            {
                continue;
            }

            fewest[key] = state.Count;
            foreach (var action in actions.Where(action => CanDo(current, action)))
            {
                queue.Enqueue((Apply(current, action), state.Count + 1), (priority.Cost + action.Cost, state.Count + 1));
            }
        }

        return null;
    }

    private static bool CanRun(WorldState world, IReadOnlyList<IGoapAction<object?>> actions, int target)
    {
        foreach (var action in actions)
        {
            if (!CanDo(world, action))
            {
                return false;
            }

            world = Apply(world, action);
        }

        return world.Get("goal") >= target;
    }

    // Its needs are met and it takes nothing below zero.
    private static bool CanDo(WorldState world, IGoapAction<object?> action)
    {
        return action.Preconditions.All(need => need.IsMet(world))
            && action.Effects.GroupBy(effect => effect.Fact).All(effects => world.Get(effects.Key) >= -effects.Sum(effect => effect.Amount)
                || effects.Sum(effect => effect.Amount) >= 0);
    }

    private static WorldState Apply(WorldState world, IGoapAction<object?> action)
    {
        var next = new WorldState();
        foreach (var name in Names)
        {
            next.Set(name, world.Get(name));
        }

        foreach (var effect in action.Effects)
        {
            next.Set(effect.Fact, next.Get(effect.Fact) + effect.Amount);
        }

        return next;
    }
}
