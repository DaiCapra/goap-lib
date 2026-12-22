namespace Artmann.Goap;

// How far one goal was when a decision was made.
public sealed class GoapGoalStatus
{
    public required GoapGoal Goal { get; init; }
    public required int Current { get; init; }
    public required int Target { get; init; }

    // True for the one goal the decision works on.
    public bool IsChosen { get; set; }

    public string Id => Goal.Id;
    public bool IsSatisfied => Current >= Target;

    // Clears the list and fills it with a status for every active goal, in the order of goals. None is chosen yet.
    public static void For(WorldState world, IReadOnlyList<GoapGoal> goals, List<GoapGoalStatus> into)
    {
        into.Clear();
        for (var i = 0; i < goals.Count; i++)
        {
            var goal = goals[i];
            if (!goal.IsActive(world))
            {
                continue;
            }

            into.Add(new GoapGoalStatus
            {
                Goal = goal,
                Current = world.Get(goal.Fact),
                Target = goal.TargetFor(world),
            });
        }
    }
}
