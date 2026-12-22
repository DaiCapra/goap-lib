namespace Artmann.Goap;

// Follows plans the way one agent would: each step runs the next action of its plan, and it decides again when
// the plan is done, no longer holds or a goal has become more important than any was when it decided. Agents may
// share a planner. With a budget they then decide one at a time,
// so Drop an agent that is taken out of the game.
public sealed class GoapAgent<TContext>(GoapPlanner<TContext> planner, IReadOnlyList<GoapGoal> goals,
    IReadOnlyList<IGoapAction<TContext>> actions)
{
    // The planner's number for the decision this agent began, while it is being made.
    private int? _decision;

    // The priority of the most important goal that was active and unmet when the plan was decided on.
    private int _topPriority;

    // The most sets of conditions to look into per step while deciding. A decision that takes more goes on in
    // the next step, for the world as it was when it began.
    public int Budget { get; set; } = int.MaxValue;

    // The plan being followed, and where in its actions the next step starts.
    public GoapPlan<TContext>? Plan { get; private set; }
    public int Next { get; private set; }

    public bool IsDeciding => _decision == planner.Decision && planner.IsDeciding;

    // Runs the next action of the plan and returns it, deciding on a plan first when there is none that holds.
    // Null when it is still deciding, waiting for the planner or has nothing to do.
    public IGoapAction<TContext>? Step(TContext context, WorldState world)
    {
        if (Plan is not null && (Next >= Plan.Actions.Count || !Plan.Holds(context, world, Next)
            || TopPriority(world) > _topPriority))
        {
            Plan = null;
        }

        if (Plan is null && !Decide(context, world))
        {
            return null;
        }

        if (Plan is null)
        {
            return null;
        }

        var action = Plan.Actions[Next++];
        action.Execute(context, world);
        return action;
    }

    // Forgets the plan and the decision being made, so the next step decides anew. For when something happened
    // that the agent can't tell, such as a goal that had no plan getting one.
    public void Drop()
    {
        if (IsDeciding)
        {
            planner.Cancel();
        }

        _decision = null;
        Plan = null;
    }

    // True when the decision is made, also when no goal has a plan.
    private bool Decide(TContext context, WorldState world)
    {
        if (!IsDeciding)
        {
            if (planner.IsDeciding)
            {
                return false;
            }

            _topPriority = TopPriority(world);
            if (Budget == int.MaxValue)
            {
                Follow(planner.Resolve(context, world, goals, actions));
                return true;
            }

            planner.Begin(context, world, goals, actions);
            _decision = planner.Decision;
        }

        if (!planner.Continue(Budget))
        {
            return false;
        }

        Follow(planner.Plan);
        return true;
    }

    private int TopPriority(WorldState world)
    {
        var top = int.MinValue;
        for (var i = 0; i < goals.Count; i++)
        {
            var goal = goals[i];
            if (goal.IsActive(world) && !goal.Desired(world).IsMet(world))
            {
                top = Math.Max(top, goal.Priority(world));
            }
        }

        return top;
    }

    private void Follow(GoapPlan<TContext>? plan)
    {
        _decision = null;
        Plan = plan;
        Next = 0;
    }
}
