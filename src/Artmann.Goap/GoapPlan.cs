namespace Artmann.Goap;

// Actions run first to last. There is always at least one.
public sealed record GoapPlan<TContext>(GoapGoal Goal, IReadOnlyList<IGoapAction<TContext>> Actions, int Cost)
{
    // True while the goal is active and the actions from next on are viable, can run in order in this world and
    // reach the goal. It doesn't tell whether another plan has become better.
    public bool Holds(TContext context, WorldState world, int next = 0)
    {
        if (!Goal.IsActive(world))
        {
            return false;
        }

        for (var i = next; i < Actions.Count; i++)
        {
            var action = Actions[i];
            if (!action.IsViable(context, world))
            {
                return false;
            }

            var preconditions = action.Preconditions;
            for (var j = 0; j < preconditions.Count; j++)
            {
                if (!preconditions[j].IsMet(ValueBefore(world, preconditions[j].Fact, next, i)))
                {
                    return false;
                }
            }

            // No fact goes below zero.
            var effects = action.Effects;
            for (var j = 0; j < effects.Count; j++)
            {
                var before = ValueBefore(world, effects[j].Fact, next, i);
                var after = ValueBefore(world, effects[j].Fact, next, i + 1);
                if (after < before && after < 0)
                {
                    return false;
                }
            }
        }

        var desired = Goal.Desired(world);
        return desired.IsMet(ValueBefore(world, desired.Fact, next, Actions.Count));
    }

    // What the fact is once the actions from next up to, not including, index have run.
    private int ValueBefore(WorldState world, string fact, int next, int index)
    {
        var value = world.Get(fact);
        for (var i = next; i < index; i++)
        {
            var effects = Actions[i].Effects;
            for (var j = 0; j < effects.Count; j++)
            {
                if (effects[j].Fact == fact)
                {
                    value += effects[j].Amount;
                }
            }
        }

        return value;
    }
}
