namespace Artmann.Goap;

// Actions run first to last. There is always at least one.
public sealed record GoapPlan<TContext>(GoapGoal Goal, IReadOnlyList<IGoapAction<TContext>> Actions, int Cost);
