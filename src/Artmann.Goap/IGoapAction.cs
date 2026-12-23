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

    // False when it can't run right now, so no plan counts on it. Asked at most once per decision, with the
    // world as it is when the decision is made.
    bool IsViable(TContext context, WorldState world);

    // False when it can't run at its turn in a plan. The world is as it will be then, once the actions before it
    // have run, and is only good during the call. Asked for every action of a plan that is found, which is then
    // passed over for the next best the search still has. That one may cost more than the cheapest that would do,
    // and no action is added to a plan to make this true: say what an action needs in Preconditions where it can
    // be said. It may be asked about the same turn more than once in a decision.
    bool IsViableAtTurn(TContext context, WorldState world) => true;

    void Execute(TContext context, WorldState world);
}
