namespace Artmann.Goap.Tests;

public class GoapGoalTests
{
    private readonly WorldState _world = new();

    private static GoapGoal Goal(int target = 4, int weight = 5, float urgentBelow = 0.5f, int urgentWeight = 100)
    {
        return new GoapGoal { Id = "g", Fact = "fact", Target = target, Weight = weight, UrgentBelow = urgentBelow, UrgentWeight = urgentWeight };
    }

    [Fact]
    public void Unconfigured_Keeps_Weight()
    {
        Assert.Equal(5, Goal(urgentBelow: 0f).Priority(_world));
    }

    [Fact]
    public void Below_Threshold_Is_Urgent()
    {
        _world.Set("fact", 1);

        Assert.Equal(100, Goal().Priority(_world));
    }

    [Fact]
    public void At_Threshold_Keeps_Weight()
    {
        _world.Set("fact", 2);

        Assert.Equal(5, Goal().Priority(_world));
    }

    [Fact]
    public void Urgent_Never_Demotes()
    {
        Assert.Equal(50, Goal(weight: 50, urgentBelow: 1f, urgentWeight: 10).Priority(_world));
    }

    [Fact]
    public void Zero_Target_Not_Urgent()
    {
        Assert.Equal(5, Goal(target: 0).Priority(_world));
    }

    [Fact]
    public void Target_Fact_Overrides_Target()
    {
        var goal = Goal() with { TargetFact = "wanted" };
        _world.Set("wanted", 3);

        Assert.Equal(new GoapCondition("fact", 3), goal.Desired(_world));
    }

    [Fact]
    public void Active_Only_At_Value()
    {
        var goal = Goal() with { ActiveFact = "mode", ActiveValue = 2 };

        Assert.False(goal.IsActive(_world));

        _world.Set("mode", 2);

        Assert.True(goal.IsActive(_world));

        _world.Set("mode", 3);

        Assert.False(goal.IsActive(_world));
    }

    [Fact]
    public void Fact_Set_To_Zero_Is_Known()
    {
        _world.Set("fact", 0);

        Assert.Equal(0, _world.Facts["fact"]);
        Assert.Equal(0, _world.Version);

        _world.Set("fact", 2);
        _world.Set("fact", 2);

        Assert.Equal(1, _world.Version);
    }
}
