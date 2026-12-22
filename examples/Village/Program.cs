using Artmann.Goap;

// A villager builds a house, and eats first whenever food runs low.
// Run it with: dotnet run --project examples/Village

// Facts are whole numbers by name. A fact that isn't set is 0.
var world = new WorldState();
world.Set("food", 2);

// Goals want a fact to reach a target. The heaviest goal that is active, unmet and has a plan wins.
GoapGoal[] goals =
[
    new() { Id = "build a house", Fact = "house" },

    // Wants two food, and counts ten times as much while less than half of that is there.
    new() { Id = "stock up on food", Fact = "food", Target = 2, UrgentBelow = 0.5f, UrgentWeight = 10 }
];

// Actions need some facts and change some. Keep the list: the planner indexes it once.
VillageAction[] actions =
[
    new("build house", needs: [new("wall", 4), new("roof", 1)], gives: [new("house", 1), new("wall", -4), new("roof", -1)]),
    new("raise wall", needs: [new("wood", 1)], gives: [new("wall", 1), new("wood", -1)]),
    new("lay roof", needs: [new("wood", 2)], gives: [new("roof", 1), new("wood", -2)]),

    // Chopping takes an axe and wears the villager out, and nobody chops while worn out.
    new("chop wood", needs: [new("axe", 1), GoapCondition.AtMost("tired", 0)], gives: [new("wood", 3), new("tired", 1)], cost: 2),
    new("rest", needs: [], gives: [new("tired", -1)]),
    new("make axe", needs: [], gives: [new("axe", 1)], cost: 3),
    new("gather berries", needs: [], gives: [new("food", 1)])
];

// One planner can serve every agent on a thread. An agent follows one plan at a time.
var planner = new GoapPlanner<Village>();
var villager = new GoapAgent<Village>(planner, goals, actions)
{
    // Looks into at most this many sets of conditions per step, so a hard decision is spread over frames.
    Budget = 50
};

var village = new Village();
for (var frame = 1; frame <= 40 && world.Get("house") == 0; frame++)
{
    // The game changes the world as it likes between steps. Here the villager eats every fifth frame.
    if (frame % 5 == 0 && world.Get("food") > 0)
    {
        world.Set("food", world.Get("food") - 1);
        Console.WriteLine($"{frame,2}  (eats, {world.Get("food")} food left)");
    }

    // A step runs the next action of the plan. The villager only searches for a plan when there is reason to:
    // at first, when a plan is done and when a fact it uses isn't what its own actions would have made it, as
    // when it has eaten. Deciding may take more than one step with a budget.
    var action = villager.Step(village, world);
    Console.WriteLine(action is null
        ? $"{frame,2}  thinking"
        : $"{frame,2}  {action.Id,-15} for: {villager.Plan!.Goal.Id}");
}

Console.WriteLine(world.Get("house") > 0 ? $"The house stands after {village.Actions} actions." : "No house yet.");

// The game's own data, handed to every action.
sealed class Village
{
    public int Actions { get; set; }
}

// An action that does what its effects say. A game would move, animate and so on in Execute, and change the
// world when that is done.
sealed class VillageAction(string id, GoapCondition[] needs, GoapEffect[] gives, int cost = 1) : IGoapAction<Village>
{
    public string Id => id;
    public int Cost => cost;
    public IReadOnlyList<GoapCondition> Preconditions => needs;
    public IReadOnlyList<GoapEffect> Effects => gives;

    // False when the action can't be done right now for a reason that isn't a fact, such as no path to a tree.
    public bool IsViable(Village village, WorldState world) => true;

    public void Execute(Village village, WorldState world)
    {
        village.Actions++;
        foreach (var effect in gives)
        {
            world.Set(effect.Fact, world.Get(effect.Fact) + effect.Amount);
        }
    }
}
