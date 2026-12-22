namespace Artmann.Goap;

public sealed class GoapSetBuilder<TAction>
{
    private readonly List<GoapGoal> _goals = [];
    private readonly List<Func<TAction>> _actions = [];

    private GoapSetBuilder()
    {
    }

    public static GoapSetBuilder<TAction> Create() => new();

    // Follow it with Requires or Toward, which say what the goal wants.
    public GoalBuilder Goal(string id)
    {
        _goals.Add(new GoapGoal { Id = id, Fact = "" });
        return new GoalBuilder(this, _goals.Count - 1);
    }

    public GoapSetBuilder<TAction> Action<T>() where T : TAction, new()
    {
        return Action(static () => new T());
    }

    public GoapSetBuilder<TAction> Action(Func<TAction> create)
    {
        _actions.Add(create);
        return this;
    }

    // Makes new actions on every call.
    public GoapSet<TAction> Build()
    {
        var actions = new List<TAction>(_actions.Count);
        foreach (var create in _actions)
        {
            actions.Add(create());
        }

        return new GoapSet<TAction>(new List<GoapGoal>(_goals), actions);
    }

    public sealed class GoalBuilder
    {
        private readonly GoapSetBuilder<TAction> _set;
        private readonly int _index;

        internal GoalBuilder(GoapSetBuilder<TAction> set, int index)
        {
            _set = set;
            _index = index;
        }

        private GoapGoal Current
        {
            get => _set._goals[_index];
            set => _set._goals[_index] = value;
        }

        public GoalBuilder Requires(string fact, int target)
        {
            Current = Current with { Fact = fact, Target = target };
            return this;
        }

        // The target is read from targetFact, so it follows the world.
        public GoalBuilder Toward(string fact, string targetFact)
        {
            Current = Current with { Fact = fact, TargetFact = targetFact };
            return this;
        }

        public GoalBuilder ActiveWhen(string fact, int value)
        {
            Current = Current with { ActiveFact = fact, ActiveValue = value };
            return this;
        }

        public GoalBuilder Priority(int priority)
        {
            Current = Current with { Weight = priority };
            return this;
        }

        public GoalBuilder UrgentWhenBelow(float fraction, int priority)
        {
            Current = Current with { UrgentBelow = fraction, UrgentWeight = priority };
            return this;
        }

        public GoalBuilder Goal(string id) => _set.Goal(id);

        public GoapSetBuilder<TAction> Action<T>() where T : TAction, new() => _set.Action<T>();

        public GoapSetBuilder<TAction> Action(Func<TAction> create) => _set.Action(create);

        public GoapSet<TAction> Build() => _set.Build();
    }
}
