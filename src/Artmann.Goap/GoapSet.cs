namespace Artmann.Goap;

// The goals and actions of one planner. TAction is the game's own action type.
public sealed class GoapSet<TAction>(IReadOnlyList<GoapGoal> goals, IReadOnlyList<TAction> actions)
{
    public IReadOnlyList<GoapGoal> Goals { get; } = goals;
    public IReadOnlyList<TAction> Actions { get; } = actions;
}
