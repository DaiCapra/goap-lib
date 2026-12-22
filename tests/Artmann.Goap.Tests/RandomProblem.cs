namespace Artmann.Goap.Tests;

// A small world with up to seven actions that give one or two facts, need up to two and use up some, needed or
// not. Some facts start below zero, some actions cost nothing, some change a fact twice and some want at most so
// much of one. The same seed always gives the same problem.
internal sealed class RandomProblem
{
    private const string Goal = "goal";

    private static readonly string[] Others = ["a", "b", "c", "d"];
    private static readonly string[] Facts = [.. Others, Goal];
    private static readonly int[] Gains = [1, 1, 2, 3];
    private static readonly int[] Losses = [-1, -1, -2];

    public WorldState World { get; } = new();
    public TestAction[] Actions { get; }
    public GoapGoal[] Goals { get; }

    public RandomProblem(int seed)
    {
        var random = new Random(seed);
        foreach (var fact in Others)
        {
            World.Set(fact, random.Next(3) == 0 ? random.Next(-2, 4) : 0);
        }

        Actions = new TestAction[random.Next(3, 8)];
        for (var i = 0; i < Actions.Length; i++)
        {
            // The first action always gives the goal, so there is a chance of a plan.
            Actions[i] = RandomAction(random, $"action{i}", i == 0 ? Goal : Pick(random, Facts));
        }

        Goals = [Build.Goal(Goal, target: random.Next(1, 4))];
    }

    public bool IsSolved => IsGoalMet(World);

    // Tries every order of actions, forward, cheapest first. Null when none reaches the goal.
    public int? CheapestCost()
    {
        var queue = new PriorityQueue<WorldState, (int Cost, int Count)>();
        var fewest = new Dictionary<string, int>();
        queue.Enqueue(World, (0, 0));
        while (queue.TryDequeue(out var world, out var spent))
        {
            if (IsGoalMet(world))
            {
                return spent.Cost;
            }

            // The same world again is only worth a look when fewer actions led to it.
            var key = string.Join(" ", Facts.Select(world.Get));
            if (spent.Count == GoapPlanner<object?>.MaxActions || spent.Count >= fewest.GetValueOrDefault(key, int.MaxValue))
            {
                continue;
            }

            fewest[key] = spent.Count;
            foreach (var action in Actions)
            {
                if (After(world, action) is { } next)
                {
                    queue.Enqueue(next, (spent.Cost + action.Cost, spent.Count + 1));
                }
            }
        }

        return null;
    }

    // True when the actions can run in this order and reach the goal.
    public bool IsSolvedBy(IReadOnlyList<IGoapAction<object?>> actions)
    {
        var world = World;
        foreach (var action in actions)
        {
            if (After(world, action) is not { } next)
            {
                return false;
            }

            world = next;
        }

        return IsGoalMet(world);
    }

    private bool IsGoalMet(WorldState world) => world.Get(Goal) >= Goals[0].Target;

    // The world once the action has run. Null when its needs aren't met or it takes a fact below zero.
    private static WorldState? After(WorldState world, IGoapAction<object?> action)
    {
        if (!action.Preconditions.All(need => need.IsMet(world)))
        {
            return null;
        }

        var next = new WorldState();
        foreach (var fact in Facts)
        {
            var change = action.Effects.Where(effect => effect.Fact == fact).Sum(effect => effect.Amount);
            var value = world.Get(fact) + change;
            if (change < 0 && value < 0)
            {
                return null;
            }

            next.Set(fact, value);
        }

        return next;
    }

    private static TestAction RandomAction(Random random, string id, string fact)
    {
        var gives = new List<GoapEffect> { new(fact, Pick(random, Gains)) };
        if (random.Next(4) == 0)
        {
            gives.Add(new(Pick(random, Facts), Pick(random, Gains)));
        }

        foreach (var lost in Facts)
        {
            if (random.Next(5) == 0)
            {
                gives.Add(new(lost, Pick(random, Losses)));
            }
        }

        var needs = Facts.OrderBy(_ => random.Next()).Take(random.Next(3))
            .Select(need => GoapCondition.AtLeast(need, random.Next(4))).ToList();
        foreach (var limited in Others)
        {
            if (random.Next(6) == 0)
            {
                needs.Add(GoapCondition.AtMost(limited, random.Next(3)));
            }
        }

        return new TestAction(id, needs.ToArray(), gives.ToArray(), cost: random.Next(4));
    }

    private static T Pick<T>(Random random, T[] from) => from[random.Next(from.Length)];
}
