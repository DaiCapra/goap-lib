namespace Artmann.Goap;

// A snapshot of one decision, for debugging and reports. Nothing in it changes with the world.
public sealed record GoapDecision
{
    // Null when there was no plan.
    public string? GoalId { get; init; }

    // The first action of the plan.
    public string? ActionId { get; init; }

    public required IReadOnlyList<string> PlanActionIds { get; init; }
    public required IReadOnlyDictionary<string, int> Facts { get; init; }

    // The goals that were active.
    public required IReadOnlyList<GoapGoalStatus> Goals { get; init; }

    // The one of Goals the plan is for. Null when there was no plan.
    public GoapGoalStatus? Chosen { get; init; }

    public bool LimitReached { get; init; }

    // Call it before the action runs, while the world is still as it was for the decision.
    public static GoapDecision Of<TContext>(GoapPlan<TContext>? plan, WorldState world, IReadOnlyList<GoapGoal> goals,
        bool limitReached)
    {
        var statuses = new List<GoapGoalStatus>(goals.Count);
        GoapGoalStatus.For(world, goals, statuses);

        var actionIds = new List<string>();
        GoapGoalStatus? chosen = null;
        if (plan is not null)
        {
            foreach (var status in statuses)
            {
                status.IsChosen = status.Id == plan.Goal.Id;
                if (status.IsChosen)
                {
                    chosen = status;
                }
            }

            foreach (var action in plan.Actions)
            {
                actionIds.Add(action.Id);
            }
        }

        return new GoapDecision
        {
            GoalId = plan?.Goal.Id,
            ActionId = plan?.Actions[0].Id,
            PlanActionIds = actionIds,
            Facts = new Dictionary<string, int>(world.Facts),
            Goals = statuses,
            Chosen = chosen,
            LimitReached = limitReached,
        };
    }
}
