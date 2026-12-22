using System.Collections.Concurrent;

namespace Artmann.Goap;

// An action whose id is its class name and whose conditions and effects are written in Configure.
public abstract class GoapAction<TContext> : IGoapAction<TContext>
{
    private const string Suffix = "Action";

    // Concurrent, as actions may be made on several threads at once.
    private static readonly ConcurrentDictionary<Type, string> Ids = new();

    // Lazy, so that Configure runs after the constructor of the derived class, and only once.
    private readonly Lazy<GoapActionConfig> _config;

    protected GoapAction()
    {
        Id = Ids.GetOrAdd(GetType(), static type => IdOf(type));
        _config = new Lazy<GoapActionConfig>(CreateConfig);
    }

    public string Id { get; }
    public virtual int Cost => 1;
    public IReadOnlyList<GoapCondition> Preconditions => _config.Value.Preconditions;
    public IReadOnlyList<GoapEffect> Effects => _config.Value.Effects;

    public virtual bool IsViable(TContext context, WorldState world) => true;

    public virtual bool IsViableAtTurn(TContext context, WorldState world) => true;

    // True when it can run now, as far as Preconditions and IsViable tell.
    public bool IsReady(TContext context, WorldState world)
    {
        var preconditions = Preconditions;
        for (var i = 0; i < preconditions.Count; i++)
        {
            if (!preconditions[i].IsMet(world))
            {
                return false;
            }
        }

        return IsViable(context, world);
    }

    public abstract void Execute(TContext context, WorldState world);

    protected virtual void Configure(GoapActionConfig action)
    {
    }

    private GoapActionConfig CreateConfig()
    {
        var config = new GoapActionConfig();
        Configure(config);
        return config;
    }

    private static string IdOf(Type type)
    {
        var name = type.Name;
        return name.EndsWith(Suffix, StringComparison.Ordinal) ? name[..^Suffix.Length] : name;
    }
}
