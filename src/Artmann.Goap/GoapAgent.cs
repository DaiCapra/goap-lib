namespace Artmann.Goap;

// Follows plans the way one agent would. Each step runs the next action of its plan. It only searches for a plan
// when it has to: at first, when a plan is done, when the next action can't run, and when a fact its goals or
// actions use has another value than the agent expects. What its own actions do by their effects is expected, so
// following a plan takes no search, and neither does waiting while nothing changes. A search gives the best plan
// for the world as it is, so a plan is replaced as soon as there is reason to.
//
// The agent can't see what isn't a fact. Drop it when its goals or actions change, or when an action that
// wasn't viable becomes so. Agents may share a planner. With a budget they then decide one at a time, so Drop an
// agent that is taken out of the game.
public sealed class GoapAgent<TContext>(GoapPlanner<TContext> planner, IReadOnlyList<GoapGoal> goals,
    IReadOnlyList<IGoapAction<TContext>> actions)
{
    // The planner's number for the decision this agent began, while it is being made.
    private int? _decision;

    // True when a decision is due whatever the world says.
    private bool _undecided = true;

    // The facts the goals and actions use, as they were at the last decision and as the actions run since have
    // changed them, and the version of the world they were last compared with.
    private readonly Dictionary<string, int> _expected = new();
    private WorldState? _world;
    private int _version;

    // The most sets of conditions to look into per step while deciding. A decision that takes more goes on in
    // the next step, for the world as it was when it began, and the agent runs nothing meanwhile.
    public int Budget { get; set; } = int.MaxValue;

    // The plan being followed, and where in its actions the next step starts.
    public GoapPlan<TContext>? Plan { get; private set; }
    public int Next { get; private set; }

    public bool IsDeciding => _decision == planner.Decision && planner.IsDeciding;

    // Runs the next action of the plan and returns it, deciding on a plan first when one is due. Null when it
    // is still deciding, waiting for the planner or has nothing to do.
    public IGoapAction<TContext>? Step(TContext context, WorldState world)
    {
        if (Plan is not null && Next >= Plan.Actions.Count)
        {
            Drop();
        }

        // A plan whose next action can't run gets one more decision.
        for (var attempt = 0; attempt < 2; attempt++)
        {
            _undecided |= HasChanged(world);
            if ((_undecided && !Decide(context, world)) || Plan is null)
            {
                return null;
            }

            if (Plan.CanRun(context, world, Next))
            {
                return Run(context, world);
            }

            Drop();
        }

        return null;
    }

    // Forgets the plan and the decision being made, so the next step decides anew.
    public void Drop()
    {
        if (IsDeciding)
        {
            planner.Cancel();
        }

        _decision = null;
        _undecided = true;
        Plan = null;
    }

    private IGoapAction<TContext> Run(TContext context, WorldState world)
    {
        var action = Plan!.Actions[Next++];
        action.Execute(context, world);

        var effects = action.Effects;
        for (var i = 0; i < effects.Count; i++)
        {
            _expected[effects[i].Fact] = _expected.GetValueOrDefault(effects[i].Fact) + effects[i].Amount;
        }

        return action;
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

            Expect(world);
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

    private void Follow(GoapPlan<TContext>? plan)
    {
        _decision = null;
        _undecided = false;
        Plan = plan;
        Next = 0;
    }

    // True when a fact the goals or actions use isn't what the agent expects.
    private bool HasChanged(WorldState world)
    {
        if (!ReferenceEquals(world, _world))
        {
            return true;
        }

        if (world.Version == _version)
        {
            return false;
        }

        foreach (var (fact, value) in _expected)
        {
            if (world.Get(fact) != value)
            {
                return true;
            }
        }

        _version = world.Version;
        return false;
    }

    // Takes the facts the goals and actions use as they are now.
    private void Expect(WorldState world)
    {
        _world = world;
        _version = world.Version;
        _expected.Clear();
        for (var i = 0; i < goals.Count; i++)
        {
            Expect(world, goals[i].Fact);
            Expect(world, goals[i].TargetFact);
            Expect(world, goals[i].ActiveFact);
        }

        for (var i = 0; i < actions.Count; i++)
        {
            var preconditions = actions[i].Preconditions;
            for (var j = 0; j < preconditions.Count; j++)
            {
                Expect(world, preconditions[j].Fact);
            }

            var effects = actions[i].Effects;
            for (var j = 0; j < effects.Count; j++)
            {
                Expect(world, effects[j].Fact);
            }
        }
    }

    private void Expect(WorldState world, string? fact)
    {
        if (fact is not null)
        {
            _expected[fact] = world.Get(fact);
        }
    }
}
