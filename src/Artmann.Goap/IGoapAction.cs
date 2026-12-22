namespace Artmann.Goap;

// TContext is the game's own data, passed through to the action.
public interface IGoapAction<in TContext>
{
    string Id { get; }

    // Never negative.
    int Cost => 1;

    IReadOnlyList<GoapCondition> Preconditions { get; }
    IReadOnlyList<GoapEffect> Effects { get; }

    // False when it can't run right now, so no plan counts on it. Asked at most once per decision.
    bool IsViable(TContext context, WorldState world);
    void Execute(TContext context, WorldState world);
}
