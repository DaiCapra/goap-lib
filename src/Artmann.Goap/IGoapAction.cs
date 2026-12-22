namespace Artmann.Goap;

// TContext is the game's own data, passed through to the action.
public interface IGoapAction<in TContext>
{
    string Id { get; }

    // Never negative: the planner refuses a list with an action that is.
    int Cost => 1;

    // All must hold. Two on one fact both count.
    IReadOnlyList<GoapCondition> Preconditions { get; }

    // No fact goes below zero: an action that takes some of a fact is only planned where that much is there,
    // whether or not Preconditions says so.
    IReadOnlyList<GoapEffect> Effects { get; }

    // False when it can't run right now, so no plan counts on it. Asked at most once per decision.
    bool IsViable(TContext context, WorldState world);
    void Execute(TContext context, WorldState world);
}
