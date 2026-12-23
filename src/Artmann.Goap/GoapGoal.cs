namespace Artmann.Goap;

// Wants Fact to reach a target.
public sealed record GoapGoal
{
    public required string Id { get; init; }
    public required string Fact { get; init; }
    public int Target { get; init; } = 1;

    // When set, the target is read from this fact instead of Target.
    public string? TargetFact { get; init; }

    // When set, the goal only competes while this fact reads exactly ActiveValue.
    public string? ActiveFact { get; init; }
    public int ActiveValue { get; init; } = 1;

    public int Weight { get; init; } = 1;

    // UrgentWeight counts instead while less than this share of the target is filled. It never lowers the priority.
    public float UrgentBelow { get; init; }
    public int UrgentWeight { get; init; }

    public bool IsActive(WorldState world) => ActiveFact is null || world.Get(ActiveFact) == ActiveValue;

    public int TargetFor(WorldState world) => TargetFact is null ? Target : world.Get(TargetFact);

    public GoapCondition Desired(WorldState world) => new(Fact, TargetFor(world));

    // A goal whose urgent weight is no higher has one priority, so its facts aren't read.
    public int Priority(WorldState world) => UrgentWeight > Weight && IsUrgent(world) ? UrgentWeight : Weight;

    private bool IsUrgent(WorldState world)
    {
        var target = TargetFor(world);
        return target > 0 && (float)world.Get(Fact) / target < UrgentBelow;
    }
}
