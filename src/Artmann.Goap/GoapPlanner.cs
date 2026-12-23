using System.Runtime.CompilerServices;

namespace Artmann.Goap;

// Searches backward from a goal to what is already true, cheapest first. The same input always gives the same plan.
// Reuses its buffers, so use one planner per thread.
public sealed class GoapPlanner<TContext>
{
    public const int MaxActions = 13;
    public const int DefaultMaxSearched = 20000;

    // One index per list of actions, kept for as long as the list is, so agents with their own actions can
    // share a planner. _index is the one for the list being resolved.
    private readonly ConditionalWeakTable<IReadOnlyList<IGoapAction<TContext>>, ActionIndex<TContext>> _indexes = new();
    private ActionIndex<TContext> _index = new();

    private readonly GoalSearch<TContext> _search = new();

    // The decision being made. It is done when there are no goals.
    private IReadOnlyList<GoapGoal>? _goals;
    private WorldState _world = new();
    private int _worldVersion;
    private readonly WorldState _snapshot = new();

    // The goal searched last. Goals are searched from the most important, and from the first among equals.
    private int _lastGoal;
    private int _lastPriority;

    // The most sets of conditions to look into for one goal. A goal that takes more counts as having no plan,
    // and LimitReached tells.
    public int MaxSearched { get; set; } = DefaultMaxSearched;

    // True when the last decision gave up on a goal at MaxSearched.
    public bool LimitReached => _search.LimitReached;

    // True from Begin until Continue has returned true.
    public bool IsDeciding => _goals is not null;

    // Goes up by one with every decision started, so a caller can tell whether the one it began is still the
    // planner's.
    public int Decision { get; private set; }

    // What the last decision came to, once Continue has returned true. Null when no goal has a plan.
    public GoapPlan<TContext>? Plan { get; private set; }

    // The cheapest plan for the most important active, unmet goal that has one. Earlier goals and actions win ties.
    // A list of actions is indexed when it is first seen and again when it holds other actions, so keep the list
    // between calls. An action's preconditions, effects and cost must stay the same while it is in a list, or
    // Invalidate must be told. The same plan object is returned for as long as a list's plan stays the same.
    //
    // Asked again with the same world, unchanged since, and the same goals, it only asks the actions what the
    // search asked them the last time, and searches again when one answers differently.
    public GoapPlan<TContext>? Resolve(TContext context, WorldState world, IReadOnlyList<GoapGoal> goals,
        IReadOnlyList<IGoapAction<TContext>> actions)
    {
        Start(context, world, goals, actions);
        var last = _index.Last;
        if (last.IsFor(world, goals, MaxSearched) && _search.Repeat(last))
        {
            Plan = last.HasPlan ? _index.LastPlan : null;
            Cancel();
            return Plan;
        }

        last.Forget();
        Continue(int.MaxValue);
        last.Remember(world, _worldVersion, goals, MaxSearched, Plan is not null, LimitReached);
        return Plan;
    }

    // Starts the decision Resolve makes, for Continue to work through a part at a time, such as some each frame.
    // It is made for the world as it is now, however the world changes before Continue is done. Starting another
    // decision drops this one.
    public void Begin(TContext context, WorldState world, IReadOnlyList<GoapGoal> goals,
        IReadOnlyList<IGoapAction<TContext>> actions)
    {
        _snapshot.CopyFrom(world);
        Start(context, _snapshot, goals, actions);
        _index.Last.Forget();
    }

    // Looks into at most this many sets of conditions. True when the decision is made and Plan holds it.
    public bool Continue(int budget)
    {
        while (_goals is not null)
        {
            if (!_search.IsSearching && !NextGoal())
            {
                Finish();
                break;
            }

            if (!_search.Continue(ref budget, MaxSearched))
            {
                return false;
            }
        }

        return true;
    }

    // Drops the decision being made, if any.
    public void Cancel()
    {
        _goals = null;
        _world = _snapshot;
        _search.Stop();
    }

    // Forgets what is known about the list, for when an action in it changed its preconditions, effects or cost.
    public void Invalidate(IReadOnlyList<IGoapAction<TContext>> actions) => _indexes.Remove(actions);

    private void Start(TContext context, WorldState world, IReadOnlyList<GoapGoal> goals,
        IReadOnlyList<IGoapAction<TContext>> actions)
    {
        Cancel();
        Decision++;
        _index = _indexes.GetOrCreateValue(actions);
        _index.Update(actions);
        _search.Start(context, world, _index);

        _goals = goals;
        _world = world;
        _worldVersion = world.Version;
        _lastGoal = -1;
        _lastPriority = int.MaxValue;
        Plan = null;
    }

    // Begins the search for the next goal worth one. False when there is none left: every goal was searched,
    // or a plan was found and the ones left are less important than its goal.
    private bool NextGoal()
    {
        var next = -1;
        var priority = 0;
        for (var i = 0; i < _goals!.Count; i++)
        {
            var goal = _goals[i];
            var its = goal.Priority(_world);
            var isLeft = its < _lastPriority || (its == _lastPriority && i > _lastGoal);
            if (isLeft && (next < 0 || its > priority) && goal.IsActive(_world) && !goal.Desired(_world).IsMet(_world))
            {
                next = i;
                priority = its;
            }
        }

        // Once a plan is found only goals as important are searched, so the last one is as important as its goal.
        if (next < 0 || (_search.FoundGoal is not null && priority < _lastPriority))
        {
            return false;
        }

        _lastGoal = next;
        _lastPriority = priority;
        _search.Begin(_goals[next]);
        return true;
    }

    private void Finish()
    {
        if (_search.FoundGoal is not null)
        {
            if (!IsFound(_index.LastPlan))
            {
                _index.LastPlan = new GoapPlan<TContext>(_search.FoundGoal, _search.FoundActions.ToArray(), _search.FoundCost);
            }

            Plan = _index.LastPlan;
        }

        Cancel();
    }

    // True when the plan is the one the search found.
    private bool IsFound(GoapPlan<TContext>? plan)
    {
        var actions = _search.FoundActions;
        if (plan is null || !ReferenceEquals(plan.Goal, _search.FoundGoal) || plan.Cost != _search.FoundCost
            || plan.Actions.Count != actions.Count)
        {
            return false;
        }

        for (var i = 0; i < actions.Count; i++)
        {
            if (!ReferenceEquals(plan.Actions[i], actions[i]))
            {
                return false;
            }
        }

        return true;
    }
}
