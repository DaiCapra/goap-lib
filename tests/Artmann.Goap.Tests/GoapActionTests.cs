namespace Artmann.Goap.Tests;

public class GoapActionTests
{
    private readonly WorldState _world = new();

    [Fact]
    public void Id_Drops_Action_Suffix()
    {
        Assert.Equal("ChopWood", new ChopWoodAction().Id);
    }

    [Fact]
    public void Id_Without_Suffix_Is_Class_Name()
    {
        Assert.Equal("Rest", new Rest().Id);
    }

    [Fact]
    public void Id_Keeps_Action_Inside_Name()
    {
        Assert.Equal("ActionHero", new ActionHeroAction().Id);
    }

    [Fact]
    public void Has_Defaults()
    {
        var action = new Rest();

        Assert.Equal(1, action.Cost);
        Assert.Empty(action.Preconditions);
        Assert.Empty(action.Effects);
        Assert.True(action.IsViable(null, _world));
        Assert.True(action.IsViableAtTurn(null, _world));
        Assert.True(action.IsReady(null, _world));
    }

    [Fact]
    public void Configure_Fills_Lists()
    {
        var action = new ChopWoodAction();

        Assert.Equal(
            [GoapCondition.AtLeast("axe", 2), GoapCondition.AtMost("wood", 5), GoapCondition.Exactly("day", 1)],
            action.Preconditions);
        Assert.Equal([new GoapEffect("wood", 3), new GoapEffect("axe", -1)], action.Effects);
    }

    [Fact]
    public void Configures_Once()
    {
        var action = new ChopWoodAction();
        Assert.Equal(0, action.Configured);

        var preconditions = action.Preconditions;
        var effects = action.Effects;

        Assert.Same(preconditions, action.Preconditions);
        Assert.Same(effects, action.Effects);
        Assert.Equal(1, action.Configured);
    }

    [Fact]
    public void Configures_Once_On_Many_Threads()
    {
        var action = new ChopWoodAction();

        Parallel.For(0, 100, _ => Assert.Equal(3, action.Preconditions.Count));

        Assert.Equal(1, action.Configured);
    }

    [Theory]
    [InlineData(2, 5, 1, true)]
    [InlineData(3, 0, 1, true)]
    [InlineData(1, 5, 1, false)]
    [InlineData(2, 6, 1, false)]
    [InlineData(2, 5, 0, false)]
    [InlineData(2, 5, 2, false)]
    public void Ready_When_Conditions_Are_Met(int axe, int wood, int day, bool ready)
    {
        SetFacts(axe, wood, day);

        Assert.Equal(ready, new ChopWoodAction().IsReady(null, _world));
    }

    [Fact]
    public void Not_Ready_When_Not_Viable()
    {
        SetFacts(axe: 2, wood: 0, day: 1);

        Assert.False(new ChopWoodAction { Viable = false }.IsReady(null, _world));
    }

    [Fact]
    public void Ready_Allocates_Nothing()
    {
        SetFacts(axe: 2, wood: 0, day: 1);
        var action = new ChopWoodAction();

        Assert.Equal(0, Allocated.By(() => action.IsReady(null, _world)));
    }

    private void SetFacts(int axe, int wood, int day)
    {
        _world.Set("axe", axe);
        _world.Set("wood", wood);
        _world.Set("day", day);
    }

    private sealed class ChopWoodAction : GoapAction<object?>
    {
        private int _configured;

        public int Configured => _configured;
        public bool Viable { get; init; } = true;

        public override bool IsViable(object? context, WorldState world) => Viable;

        public override void Execute(object? context, WorldState world)
        {
        }

        protected override void Configure(GoapActionConfig action)
        {
            Interlocked.Increment(ref _configured);
            action.Requires("axe", 2);
            action.RequiresAtMost("wood", 5);
            action.RequiresExactly("day", 1);
            action.EffectsFact("wood", 3);
            action.EffectsFact("axe", -1);
        }
    }

    private sealed class Rest : GoapAction<object?>
    {
        public override void Execute(object? context, WorldState world)
        {
        }
    }

    private sealed class ActionHeroAction : GoapAction<object?>
    {
        public override void Execute(object? context, WorldState world)
        {
        }
    }
}
