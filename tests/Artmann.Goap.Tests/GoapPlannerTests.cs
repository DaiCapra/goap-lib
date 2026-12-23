using static Artmann.Goap.Tests.Build;

namespace Artmann.Goap.Tests;

public class GoapPlannerTests
{
    private readonly GoapPlanner<object?> _planner = new();
    private readonly WorldState _world = new();

    private GoapPlan<object?>? Resolve(GoapGoal[] goals, params TestAction[] actions)
    {
        return _planner.Resolve(null, _world, goals, actions);
    }

    // The ids of the plan's actions. Null when there is no plan.
    private string? Plan(GoapGoal goal, params TestAction[] actions)
    {
        return Resolve([goal], actions) is { } plan ? string.Join(" ", plan.Actions.Select(action => action.Id)) : null;
    }

    // The id of the goal that gets the plan.
    private string? Chosen(GoapGoal[] goals, params TestAction[] actions) => Resolve(goals, actions)?.Goal.Id;

    private void Begin(GoapGoal[] goals, params TestAction[] actions) => _planner.Begin(null, _world, goals, actions);

    private void Finish(int budget)
    {
        while (!_planner.Continue(budget))
        {
        }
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
            new TestAction("expensive", [], [new("ready", 1)], cost: 10),
            new TestAction("cheap", [new("helper", 1)], [new("ready", 1)]),
            Make("helper"));

        Assert.Equal(["helper", "cheap"], plan!.Actions.Select(action => action.Id));
        Assert.Equal(2, plan.Cost);
    }

    [Fact]
    public void First_Action_Wins_Tie()
    {
        Assert.Equal("a", Plan(Goal("ready"), new TestAction("a", [], [new("ready", 1)]), new TestAction("b", [], [new("ready", 1)])));
    }

    [Fact]
    public void Blocks_Impossible_Action()
    {
        Assert.Null(Plan(Goal("ready"), Make("ready", "wood")));
    }

    [Fact]
    public void Blocks_Unviable_Action()
    {
        Assert.Null(Plan(Goal("ready"), new TestAction("ready", [], [new("ready", 1)]) { Viable = false }));
    }

    [Fact]
    public void Viable_At_Turn_Sees_What_Came_Before()
    {
        // Selling takes an odd number of goods, which no condition can say.
        var seen = -1;
        var sell = new TestAction("sell", [new("goods", 1)], [new("coin", 1)], atTurn: world =>
        {
            seen = world.Get("goods");
            return seen % 2 == 1;
        });

        Assert.Equal("goods sell", Plan(Goal("coin"), sell, Make("goods")));
        Assert.Equal(1, seen);
        Assert.Equal(0, _world.Get("goods"));
    }

    [Fact]
    public void Nothing_Is_Added_To_Be_Viable_At_Turn()
    {
        // One more of the goods would do, but nothing tells the planner.
        var sell = new TestAction("sell", [new("goods", 1)], [new("coin", 1)], atTurn: world => world.Get("goods") % 2 == 1);
        _world.Set("goods", 2);

        Assert.Null(Plan(Goal("coin"), sell, Make("goods")));
    }

    [Fact]
    public void Plan_Not_Viable_At_Turn_Is_Passed_Over()
    {
        var cheap = new TestAction("cheap", [], [new("ready", 1)], atTurn: _ => false);
        var other = new TestAction("other", [], [new("ready", 1)], cost: 2);

        Assert.Equal("other", Plan(Goal("ready"), cheap, other));
        Assert.Null(Plan(Goal("ready"), cheap));
    }

    [Fact]
    public void Same_Conditions_Another_Way_Is_Still_Found()
    {
        // Both tools make the same conditions, and only the second lets the work be done.
        var work = new TestAction("work", [new("tool", 1)], [new("ready", 1)], atTurn: world => world.Get("saw") == 1);

        Assert.Equal("saw work", Plan(Goal("ready"), work,
            new TestAction("axe", [], [new("tool", 1), new("axe", 1)]),
            new TestAction("saw", [], [new("tool", 1), new("saw", 1)])));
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
        Assert.Equal("wood roof wall house", Plan(Goal("house"), HouseActions()));
    }

    [Fact]
    public void Spent_Need_Keeps_Its_Place()
    {
        // The trade gives one coin and needs two, so coins stay ahead of the permit.
        Assert.Equal("permit coin coin trade", Plan(Goal("coin", target: 3),
            new TestAction("trade", [new("coin", 2), new("permit", 1)], [new("coin", 3)]),
            new TestAction("coin", [new("open", 1)], [new("coin", 1)]),
            new TestAction("permit", [], [new("permit", 1), new("open", 1)])));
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
            new TestAction("arm", [new("table", 1)], [new("armed", 1)]),
            new TestAction("table", [], [new("table", 1), new("pickaxe", 1)])));
    }

    [Fact]
    public void Limited_Stock_Is_Not_Spent_Twice()
    {
        _world.Set("brick", 1);

        Assert.Equal("wall roof house", Plan(Goal("house"), Make("house", "wall", "roof"),
            new TestAction("wall", [new("brick", 1)], [new("wall", 1), new("brick", -1)]), Make("roof", "wall")));
    }

    [Fact]
    public void Used_Up_Need_Is_Made_Again()
    {
        // The house needs the tool back after the wall used it up, and only a wall makes a new one possible.
        _world.Set("tool", 1);

        Assert.Equal("wall tool house", Plan(Goal("house"), Make("house", "wall", "tool"),
            new TestAction("wall", [new("tool", 1)], [new("wall", 1), new("tool", -1)]), Make("tool", "wall")));
    }

    [Fact]
    public void Nothing_Is_Taken_Below_Zero()
    {
        // The key costs a coin that nothing says it needs.
        TestAction[] actions =
        [
            new TestAction("trade", [new("key", 1)], [new("coin", 1)]),
            new TestAction("key", [], [new("key", 1), new("coin", -1)])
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
            new TestAction("trade", [new("key", 1)], [new("coin", 2)]),
            new TestAction("key", [new("coin", 1)], [new("key", 1), new("coin", -2)])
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
        Assert.Null(Plan(Goal("coin"), new TestAction("swap", [], [new("coin", 1), new("coin", -1)])));
        Assert.Null(Plan(Goal("coin"), new TestAction("swap", [], [new("coin", -1), new("coin", 1)])));
        Assert.Equal("gain", Plan(Goal("coin"), new TestAction("gain", [], [new("coin", -1), new("coin", 2)])));
    }

    [Fact]
    public void Too_Much_Is_Lowered()
    {
        _world.Set("danger", 2);

        Assert.Equal("flee flee rest", Plan(Goal("rested"),
            new TestAction("rest", [GoapCondition.AtMost("danger", 0)], [new("rested", 1)]),
            new TestAction("flee", [], [new("danger", -1)])));
    }

    [Fact]
    public void Too_Much_Made_On_The_Way_Is_Lowered()
    {
        // The fire that cooks the meal has to be out before the meal is eaten.
        Assert.Equal("fire cook douse eat", Plan(Goal("fed"),
            new TestAction("eat", [new("meal", 1), GoapCondition.AtMost("fire", 0)], [new("fed", 1)]),
            new TestAction("cook", [new("fire", 1)], [new("meal", 1)]),
            new TestAction("fire", [], [new("fire", 1)]),
            new TestAction("douse", [], [new("fire", -1)])));
    }

    [Fact]
    public void No_Plan_When_Too_Much_Stays()
    {
        _world.Set("danger", 1);

        Assert.Null(Plan(Goal("rested"), new TestAction("rest", [GoapCondition.AtMost("danger", 0)], [new("rested", 1)])));
    }

    [Fact]
    public void Needs_Nothing_Can_Meet_Block_The_Action()
    {
        Assert.Null(Plan(Goal("ready"),
            new TestAction("ready", [new("tool", 2), GoapCondition.AtMost("tool", 1)], [new("ready", 1)]), Make("tool")));
    }

    [Fact]
    public void Exact_Need_Is_Met()
    {
        TestAction[] actions = [new TestAction("ready", [GoapCondition.Exactly("step", 2)], [new("ready", 1)]), Make("step")];

        Assert.Equal("step step ready", Plan(Goal("ready"), actions));

        _world.Set("step", 3);

        Assert.Null(Plan(Goal("ready"), actions));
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
            var problem = new RandomProblem(seed);
            if (problem.IsSolved)
            {
                continue;
            }

            var expected = problem.CheapestCost();
            var plan = _planner.Resolve(null, problem.World, problem.Goals, problem.Actions);

            Assert.True(expected == plan?.Cost, $"Seed {seed}: expected {expected}, got {plan?.Cost}");
            if (plan is not null)
            {
                Assert.True(problem.IsSolvedBy(plan.Actions), $"Seed {seed}: the plan can't run");
                Assert.True(plan.Cost == plan.Actions.Sum(action => action.Cost), $"Seed {seed}: the cost is wrong");
            }

            // A little at a time comes to the same plan.
            _planner.Begin(null, problem.World, problem.Goals, problem.Actions);
            Finish(budget: 3);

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
        Assert.Throws<ArgumentException>(() => Plan(Goal("ready"), new TestAction("ready", [], [new("ready", 1)], cost: -1)));
    }

    [Fact]
    public void Changed_Action_Counts_Once_Invalidated()
    {
        var cheap = new TestAction("cheap", [], [new("ready", 1)]);
        TestAction[] actions = [cheap, new TestAction("other", [], [new("ready", 1)], cost: 2)];

        Assert.Equal("cheap", Plan(Goal("ready"), actions));

        cheap.Cost = 3;

        Assert.Equal("cheap", Plan(Goal("ready"), actions));

        _planner.Invalidate(actions);

        Assert.Equal("other", Plan(Goal("ready"), actions));
    }

    [Fact]
    public void Cost_And_Check_At_Turn_Can_Be_Left_Out()
    {
        var plan = _planner.Resolve(null, _world, [Goal("ready")], [new PlainAction()]);

        Assert.Equal(1, plan!.Cost);
    }

    // Says no more than an action has to.
    private sealed class PlainAction : IGoapAction<object?>
    {
        public string Id => "ready";
        public IReadOnlyList<GoapCondition> Preconditions => [];
        public IReadOnlyList<GoapEffect> Effects { get; } = [new("ready", 1)];

        public bool IsViable(object? context, WorldState world) => true;

        public void Execute(object? context, WorldState world)
        {
        }
    }

    // Budget

    [Fact]
    public void Decision_Is_Made_In_Parts()
    {
        GoapGoal[] goals = [Goal("house")];
        var actions = HouseActions();
        var expected = Resolve(goals, actions);

        Begin(goals, actions);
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
        Begin([Goal("bed", target: 2)], Make("bed"));
        _world.Set("bed", 1);
        Finish(budget: 1);

        Assert.Equal(2, _planner.Plan!.Actions.Count);
    }

    [Fact]
    public void New_Decision_Drops_The_One_Begun()
    {
        TestAction[] actions = [Make("house", "wall"), Make("wall"), Make("food")];

        Begin([Goal("house")], actions);
        _planner.Continue(1);

        Assert.Equal("food", Chosen([Goal("food")], actions));
        Assert.True(_planner.Continue(1));
        Assert.Equal("food", _planner.Plan!.Goal.Id);
    }

    [Fact]
    public void Search_Gives_Up_At_Limit()
    {
        GoapGoal[] goals = [Goal("house", weight: 5), Goal("food")];
        TestAction[] actions = [.. HouseActions(), Make("food")];

        _planner.MaxSearched = 2;

        Assert.Equal("food", Chosen(goals, actions));
        Assert.True(_planner.LimitReached);

        _planner.MaxSearched = GoapPlanner<object?>.DefaultMaxSearched;

        Assert.Equal("house", Chosen(goals, actions));
        Assert.False(_planner.LimitReached);
    }

    // Goals

    [Fact]
    public void Higher_Priority_Goal_Wins()
    {
        Assert.Equal("power", Chosen([Goal("food"), Goal("power", weight: 5), Goal("fun")],
            Make("food"), Make("power"), Make("fun")));
    }

    [Fact]
    public void Less_Important_Goal_Is_Not_Searched()
    {
        var wall = Make("wall");

        Assert.Equal("power", Chosen([Goal("house"), Goal("power", weight: 5)], Make("house", "wall"), wall, Make("power")));
        Assert.Equal(0, wall.Asked);
    }

    [Fact]
    public void Cheaper_Goal_Wins_Tie()
    {
        Assert.Equal("food", Chosen([Goal("power"), Goal("food")], Make("power", "fuel"), Make("fuel"), Make("food")));
    }

    [Fact]
    public void Blocked_Goal_Is_Skipped()
    {
        Assert.Equal("food", Chosen([Goal("power", weight: 5), Goal("food")], Make("food")));
    }

    [Fact]
    public void Met_Goal_Is_Skipped()
    {
        _world.Set("fed", 1);

        Assert.Equal("ready", Chosen([Goal("fed", weight: 10), Goal("ready")], Make("fed"), Make("ready")));
    }

    [Fact]
    public void Inactive_Goal_Is_Skipped()
    {
        var gated = Goal("gated", weight: 10) with { ActiveFact = "mode" };

        Assert.Equal("ready", Chosen([gated, Goal("ready")], Make("gated"), Make("ready")));
    }

    // Garbage

    [Fact]
    public void Search_Without_Plan_Allocates_Nothing()
    {
        GoapGoal[] goals = [Goal("ready")];
        TestAction[] actions = [Make("ready", "tool", "wood"), Make("tool", "ore"), Make("ore")];

        Assert.Equal(0, Allocated.By(() => Assert.Null(Resolve(goals, actions))));
    }

    [Fact]
    public void Same_Plan_Allocates_Nothing()
    {
        // Two agents with their own actions share the planner, and the first has two goals with a plan.
        GoapGoal[] goals = [Goal("house"), Goal("food")];
        TestAction[] actions = [Make("house", "wall"), Make("wall"), Make("food")];
        GoapGoal[] otherGoals = [Goal("bed")];
        TestAction[] otherActions = [Make("bed", "wood"), Make("wood")];
        var plan = Resolve(goals, actions);
        var otherPlan = Resolve(otherGoals, otherActions);

        Assert.NotNull(plan);
        Assert.NotNull(otherPlan);
        Assert.Equal(0, Allocated.By(() =>
        {
            Assert.Same(plan, Resolve(goals, actions));
            Assert.Same(otherPlan, Resolve(otherGoals, otherActions));
        }));
    }

    [Fact]
    public void Parts_Allocate_Nothing()
    {
        GoapGoal[] goals = [Goal("house")];
        TestAction[] actions = [Make("house", "wall"), Make("wall")];
        _world.Set("mood", 1);

        Assert.Equal(0, Allocated.By(() =>
        {
            Begin(goals, actions);
            Finish(budget: 1);
        }));
        Assert.NotNull(_planner.Plan);
    }

    [Fact]
    public void Changed_Plan_Is_A_New_Plan()
    {
        GoapGoal[] goals = [Goal("bed", target: 2)];
        TestAction[] actions = [Make("bed")];

        var first = Resolve(goals, actions);
        _world.Set("bed", 1);
        var second = Resolve(goals, actions);

        Assert.Equal(2, first!.Actions.Count);
        Assert.Single(second!.Actions);
    }

    // The same decision again

    [Fact]
    public void Same_Facts_Ask_Each_Action_Once_More()
    {
        GoapGoal[] goals = [Goal("house")];
        var actions = HouseActions();
        var plan = Resolve(goals, actions);

        Assert.Same(plan, Resolve(goals, actions));
        Assert.All(actions, action => Assert.Equal(2, action.Asked));
    }

    [Fact]
    public void Action_No_Longer_Viable_Changes_The_Plan_With_The_Same_Facts()
    {
        GoapGoal[] goals = [Goal("ready")];
        var cheap = new TestAction("cheap", [], [new("ready", 1)]);
        TestAction[] actions = [cheap, new TestAction("other", [], [new("ready", 1)], cost: 2)];

        Assert.Equal("cheap", Resolve(goals, actions)!.Actions[0].Id);

        cheap.Viable = false;

        Assert.Equal("other", Resolve(goals, actions)!.Actions[0].Id);
        Assert.Equal("other", Resolve(goals, actions)!.Actions[0].Id);

        cheap.Viable = true;

        Assert.Equal("cheap", Resolve(goals, actions)!.Actions[0].Id);
    }

    [Fact]
    public void Turn_No_Longer_Viable_Changes_The_Plan_With_The_Same_Facts()
    {
        GoapGoal[] goals = [Goal("ready")];
        var isOpen = true;
        TestAction[] actions =
        [
            new TestAction("cheap", [], [new("ready", 1)], atTurn: _ => isOpen),
            new TestAction("other", [], [new("ready", 1)], cost: 2),
        ];

        Assert.Equal("cheap", Resolve(goals, actions)!.Actions[0].Id);

        isOpen = false;

        Assert.Equal("other", Resolve(goals, actions)!.Actions[0].Id);
    }

    [Fact]
    public void No_Plan_Is_Found_Again_Once_An_Action_Is_Viable()
    {
        GoapGoal[] goals = [Goal("ready")];
        TestAction[] actions = [new TestAction("ready", [], [new("ready", 1)]) { Viable = false }];

        Assert.Null(Resolve(goals, actions));
        Assert.Null(Resolve(goals, actions));

        actions[0].Viable = true;

        Assert.NotNull(Resolve(goals, actions));
    }

    [Fact]
    public void Other_Goals_Or_Limit_Search_Again_With_The_Same_Facts()
    {
        GoapGoal[] goals = [Goal("house", weight: 5), Goal("food")];
        TestAction[] actions = [.. HouseActions(), Make("food")];

        Assert.Equal("house", Chosen(goals, actions));
        Assert.Equal("food", Chosen([goals[1]], actions));

        _planner.MaxSearched = 2;

        Assert.Equal("food", Chosen(goals, actions));
        Assert.True(_planner.LimitReached);
        Assert.Equal("food", Chosen(goals, actions));
        Assert.True(_planner.LimitReached);
    }

    [Fact]
    public void Decision_In_Parts_Is_Not_Taken_For_The_Last_One()
    {
        GoapGoal[] goals = [Goal("ready")];
        var cheap = new TestAction("cheap", [], [new("ready", 1)]);
        TestAction[] actions = [cheap, new TestAction("other", [], [new("ready", 1)], cost: 2)];

        Assert.Equal("cheap", Resolve(goals, actions)!.Actions[0].Id);

        cheap.Viable = false;
        Begin(goals, actions);
        Finish(budget: 1);
        cheap.Viable = true;

        Assert.Equal("cheap", Resolve(goals, actions)!.Actions[0].Id);
    }

    [Fact]
    public void Random_Decisions_Match_A_New_Planner()
    {
        for (var seed = 0; seed < 300; seed++)
        {
            var problem = new RandomProblem(seed);
            var random = new Random(seed);
            for (var step = 0; step < 12; step++)
            {
                // Most steps leave the facts alone, so that the last decision is asked for again.
                var change = random.Next(6);
                if (change == 0)
                {
                    problem.World.Set("a", random.Next(-1, 4));
                }
                else if (change <= 2)
                {
                    var action = problem.Actions[random.Next(problem.Actions.Length)];
                    action.Viable = !action.Viable;
                }

                var asked = problem.Actions.Select(action => action.Asked).ToArray();
                var plan = _planner.Resolve(null, problem.World, problem.Goals, problem.Actions);
                var kept = problem.Actions.Select((action, i) => action.Asked - asked[i]).ToArray();

                asked = problem.Actions.Select(action => action.Asked).ToArray();
                var expected = new GoapPlanner<object?>().Resolve(null, problem.World, problem.Goals, problem.Actions);
                var fresh = problem.Actions.Select((action, i) => action.Asked - asked[i]).ToArray();

                Assert.True(expected?.Cost == plan?.Cost, $"Seed {seed}, step {step}: another cost");
                Assert.True(
                    (expected?.Actions ?? []).SequenceEqual(plan?.Actions ?? []),
                    $"Seed {seed}, step {step}: another plan");
                Assert.True(kept.SequenceEqual(fresh), $"Seed {seed}, step {step}: the actions were asked differently");
            }
        }
    }
}
