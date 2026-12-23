namespace Artmann.Goap;

// An action as the search sees it.
internal sealed class Candidate<TContext>
{
    public Candidate(IGoapAction<TContext> action)
    {
        Action = action;
        Cost = action.Cost;

        var changes = new List<GoapEffect>();
        foreach (var effect in action.Effects)
        {
            var index = changes.FindIndex(change => change.Fact == effect.Fact);
            if (index < 0)
            {
                changes.Add(effect);
            }
            else
            {
                changes[index] = effect with { Amount = changes[index].Amount + effect.Amount };
            }
        }

        changes.RemoveAll(static change => change.Amount == 0);

        CanRun = true;
        var needs = new List<GoapCondition>();
        foreach (var precondition in action.Preconditions)
        {
            CanRun &= Require(needs, precondition);
        }

        // No fact goes below zero, so an action needs at least as much of a fact as it takes.
        foreach (var change in changes)
        {
            if (change.Amount < 0)
            {
                CanRun &= Require(needs, new GoapCondition(change.Fact, -change.Amount));
            }
        }

        Changes = changes.ToArray();
        Needs = needs.ToArray();
    }

    public IGoapAction<TContext> Action { get; }
    public int Cost { get; }

    // What the action adds to each fact it changes, all its effects on that fact taken together.
    public GoapEffect[] Changes { get; }

    // One condition per fact: what all its preconditions on the fact allow, and no less than it takes.
    public GoapCondition[] Needs { get; }

    // False when its needs can never all be met, so no plan counts on it.
    public bool CanRun { get; }

    // Asked at most once per decision. Null until then.
    public bool? IsViable { get; set; }

    // True once the search of this decision has come to it.
    public bool IsMet { get; set; }

    // Fills before with what must be true before the action: its changes move what is desired the other way, then
    // its needs narrow it. False when nothing can be both. Desired facts stay ahead of new needs, which decides
    // what the plan does first.
    public bool Regress(List<GoapCondition> desired, List<GoapCondition> before)
    {
        before.Clear();
        before.AddRange(desired);

        foreach (var change in Changes)
        {
            var index = IndexOf(before, change.Fact);
            if (index >= 0)
            {
                var (fact, least, most) = before[index];
                before[index] = new GoapCondition(fact, least == int.MinValue ? least : least - change.Amount,
                    most == int.MaxValue ? most : most - change.Amount);
            }
        }

        foreach (var need in Needs)
        {
            if (!Require(before, need))
            {
                return false;
            }
        }

        return true;
    }

    // Adds the condition, or narrows the one already there for its fact. False when nothing can meet it.
    private static bool Require(List<GoapCondition> conditions, GoapCondition condition)
    {
        var index = IndexOf(conditions, condition.Fact);
        if (index < 0)
        {
            conditions.Add(condition);
        }
        else
        {
            condition = new GoapCondition(condition.Fact, Math.Max(condition.Minimum, conditions[index].Minimum),
                Math.Min(condition.Maximum, conditions[index].Maximum));
            conditions[index] = condition;
        }

        return condition.Minimum <= condition.Maximum;
    }

    private static int IndexOf(List<GoapCondition> conditions, string fact)
    {
        for (var i = 0; i < conditions.Count; i++)
        {
            if (conditions[i].Fact == fact)
            {
                return i;
            }
        }

        return -1;
    }
}
