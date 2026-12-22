namespace Artmann.Goap;

// Actions run first to last. There is always at least one.
public sealed record GoapPlan<TContext>(GoapGoal Goal, IReadOnlyList<IGoapAction<TContext>> Actions, int Cost)
{
    // True while the goal is active and the actions from next on are viable, can run in order in this world and
    // reach the goal. Only the next action is asked whether it is viable at its turn, which is now. It doesn't
    // tell whether another plan has become better.
    public bool Holds(TContext context, WorldState world, int next = 0)
    {
        if (!Goal.IsActive(world))
        {
            return false;
        }

        for (var i = next; i < Actions.Count; i++)
        {
            if (!CanRun(context, world, next, i))
            {
                return false;
            }
        }

        var desired = Goal.Desired(world);
        return desired.IsMet(ValueBefore(world, desired.Fact, next, Actions.Count));
    }

    // True when the action at index is viable and this world has what it needs and takes.
    public bool CanRun(TContext context, WorldState world, int index) => CanRun(context, world, index, index);

    // True when the action at index is viable and has what it needs and takes, once the actions from next up to
    // it have run.
    private bool CanRun(TContext context, WorldState world, int next, int index)
    {
        var action = Actions[index];
        if (!action.IsViable(context, world) || (index == next && !action.IsViableAtTurn(context, world)))
        {
            return false;
        }

        var preconditions = action.Preconditions;
        for (var i = 0; i < preconditions.Count; i++)
        {
            if (!preconditions[i].IsMet(ValueBefore(world, preconditions[i].Fact, next, index)))
            {
                return false;
            }
        }

        // No fact goes below zero.
        var effects = action.Effects;
        for (var i = 0; i < effects.Count; i++)
        {
            var before = ValueBefore(world, effects[i].Fact, next, index);
            var after = ValueBefore(world, effects[i].Fact, next, index + 1);
            if (after < before && after < 0)
            {
                return false;
            }
        }

        return true;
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
