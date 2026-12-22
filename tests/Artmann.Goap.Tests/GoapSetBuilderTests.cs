namespace Artmann.Goap.Tests;

public class GoapSetBuilderTests
{
    private static GoapSetBuilder<GameAction> Builder() => GoapSetBuilder<GameAction>.Create();

    // Goals

    [Fact]
    public void Requires_Sets_Fact_And_Target()
    {
        AssertGoal(new() { Id = "HaveWood", Fact = "wood", Target = 5 }, Builder().Goal("HaveWood").Requires("wood", 5));
    }

    [Fact]
    public void Toward_Sets_Target_Fact()
    {
        AssertGoal(new() { Id = "HaveBeds", Fact = "beds", TargetFact = "people" },
            Builder().Goal("HaveBeds").Toward("beds", "people"));
    }

    [Fact]
    public void Active_When_Sets_Active_Fact()
    {
        AssertGoal(new() { Id = "HaveWood", Fact = "wood", Target = 5, ActiveFact = "winter", ActiveValue = 2 },
            Builder().Goal("HaveWood").Requires("wood", 5).ActiveWhen("winter", 2));
    }

    [Fact]
    public void Priority_Sets_Weight()
    {
        AssertGoal(new() { Id = "HaveWood", Fact = "wood", Target = 5, Weight = 70 },
            Builder().Goal("HaveWood").Requires("wood", 5).Priority(70));
    }

    [Fact]
    public void Urgent_When_Below_Sets_Urgent_Weight()
    {
        AssertGoal(new() { Id = "HaveWood", Fact = "wood", Target = 5, UrgentBelow = 0.5f, UrgentWeight = 200 },
            Builder().Goal("HaveWood").Requires("wood", 5).UrgentWhenBelow(0.5f, priority: 200));
    }

    [Fact]
    public void Keeps_Goals_In_Order()
    {
        var set = Builder()
            .Goal("HaveWood")
                .Requires("wood", 5)
                .Priority(2)
            .Goal("HaveFire")
                .Requires("fire", 1)
            .Build();

        Assert.Equal(
            [
                new GoapGoal { Id = "HaveWood", Fact = "wood", Target = 5, Weight = 2 },
                new GoapGoal { Id = "HaveFire", Fact = "fire" },
            ],
            set.Goals);
    }

    [Fact]
    public void Built_Set_Ignores_Later_Changes()
    {
        var builder = Builder();
        var goal = builder.Goal("HaveWood").Requires("wood", 5);
        var set = builder.Build();

        goal.Priority(9).Goal("HaveFire").Action<ChopWoodAction>();

        Assert.Equal(1, Assert.Single(set.Goals).Weight);
        Assert.Empty(set.Actions);
    }

    // Actions

    [Fact]
    public void Adds_Actions_In_Order()
    {
        var set = Builder()
            .Goal("HaveFire")
                .Requires("fire", 1)
            .Action<ChopWoodAction>()
            .Action(() => new LightFireAction(7))
            .Build();

        Assert.IsType<ChopWoodAction>(set.Actions[0]);
        Assert.Equal(7, Assert.IsType<LightFireAction>(set.Actions[1]).Cost);
        Assert.Equal(2, set.Actions.Count);
    }

    [Fact]
    public void Goal_Takes_Action_Function()
    {
        var set = Builder().Goal("HaveFire").Requires("fire", 1).Action(() => new LightFireAction(7)).Build();

        Assert.IsType<LightFireAction>(Assert.Single(set.Actions));
    }

    [Fact]
    public void Each_Build_Makes_New_Actions()
    {
        var builder = Builder().Action<ChopWoodAction>().Action(() => new LightFireAction(1));

        var first = builder.Build();
        var second = builder.Build();

        Assert.NotSame(first.Actions[0], second.Actions[0]);
        Assert.NotSame(first.Actions[1], second.Actions[1]);
    }

    // Planning

    [Fact]
    public void Set_Of_Game_Actions_Plans()
    {
        var set = Builder()
            .Goal("HaveFire")
                .Requires("fire", 1)
            .Action<ChopWoodAction>()
            .Action(() => new LightFireAction(1))
            .Build();

        // The list of the game's own type goes to the planner as it is.
        var plan = new GoapPlanner<object?>().Resolve(null, new WorldState(), set.Goals, set.Actions);

        Assert.Equal(["ChopWood", "LightFire"], plan!.Actions.Select(action => action.Id));
    }

    [Fact]
    public void Set_Of_Interface_Actions_Plans()
    {
        var set = GoapSetBuilder<IGoapAction<object?>>.Create()
            .Goal("HaveWood")
                .Requires("wood", 1)
            .Action<ChopWoodAction>()
            .Build();

        var plan = new GoapPlanner<object?>().Resolve(null, new WorldState(), set.Goals, set.Actions);

        Assert.Equal("ChopWood", Assert.Single(plan!.Actions).Id);
    }

    private static void AssertGoal(GoapGoal expected, GoapSetBuilder<GameAction>.GoalBuilder built)
    {
        Assert.Equal(expected, Assert.Single(built.Build().Goals));
    }

    // Stands for a game's own base class.
    private abstract class GameAction : GoapAction<object?>
    {
        public override void Execute(object? context, WorldState world)
        {
        }
    }

    private sealed class ChopWoodAction : GameAction
    {
        protected override void Configure(GoapActionConfig action)
        {
            action.EffectsFact("wood", 1);
        }
    }

    private sealed class LightFireAction(int cost) : GameAction
    {
        public override int Cost => cost;

        protected override void Configure(GoapActionConfig action)
        {
            action.Requires("wood", 1);
            action.EffectsFact("wood", -1);
            action.EffectsFact("fire", 1);
        }
    }
}
