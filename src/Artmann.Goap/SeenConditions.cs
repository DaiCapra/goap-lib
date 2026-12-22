namespace Artmann.Goap;

// Remembers the sets of conditions a search has met, whatever their order, so it doesn't search one again
// unless it got there cheaper or in fewer actions. This also ends loops.
internal sealed class SeenConditions
{
    private readonly Dictionary<string, int> _factIds = new();
    private readonly Dictionary<UInt128, (int Cost, int Depth)> _seen = new();

    public void Clear() => _seen.Clear();

    // False when the set was already met at no higher cost and depth.
    public bool Add(List<GoapCondition> conditions, int cost, int depth)
    {
        var key = Key(conditions);
        if (_seen.TryGetValue(key, out var seen) && seen.Cost <= cost && seen.Depth <= depth)
        {
            return false;
        }

        _seen[key] = (cost, depth);
        return true;
    }

    // A sum, so order doesn't matter. At 128 bits two sets never share a key in practice.
    private UInt128 Key(List<GoapCondition> conditions)
    {
        UInt128 key = 0;
        foreach (var condition in conditions)
        {
            if (!_factIds.TryGetValue(condition.Fact, out var id))
            {
                _factIds[condition.Fact] = id = _factIds.Count;
            }

            var bits = ((ulong)id << 32) | BitConverter.SingleToUInt32Bits(condition.Minimum);
            key += new UInt128(Mix(bits + 0x9E3779B97F4A7C15), Mix(bits ^ 0xD1B54A32D192ED03));
        }

        return key;
    }

    // SplitMix64's finalizer, which spreads every input bit over the whole result.
    private static ulong Mix(ulong value)
    {
        value = (value ^ (value >> 30)) * 0xBF58476D1CE4E5B9;
        value = (value ^ (value >> 27)) * 0x94D049BB133111EB;
        return value ^ (value >> 31);
    }
}
