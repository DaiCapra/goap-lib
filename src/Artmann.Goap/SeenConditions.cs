namespace Artmann.Goap;

// Remembers the sets of conditions a search has met, whatever their order, so it doesn't search one again
// unless it got there cheaper or in fewer actions. This also ends loops.
internal sealed class SeenConditions
{
    private readonly Dictionary<string, int> _factIds = new();

    // Each set has a chain of visits in _visits, none of which is as good as another in both cost and depth.
    private readonly Dictionary<UInt128, int> _firstVisit = new();
    private readonly List<(int Cost, int Depth, int Next)> _visits = [];

    public void Clear()
    {
        _factIds.Clear();
        _firstVisit.Clear();
        _visits.Clear();
    }

    // False when the set was already met at no higher cost and depth.
    public bool Add(List<GoapCondition> conditions, int cost, int depth)
    {
        var key = Key(conditions);
        var first = _firstVisit.GetValueOrDefault(key, -1);
        var worse = -1;
        for (var i = first; i >= 0; i = _visits[i].Next)
        {
            var visit = _visits[i];
            if (visit.Cost <= cost && visit.Depth <= depth)
            {
                return false;
            }

            if (worse < 0 && cost <= visit.Cost && depth <= visit.Depth)
            {
                worse = i;
            }
        }

        if (worse >= 0)
        {
            _visits[worse] = (cost, depth, _visits[worse].Next);
            return true;
        }

        _visits.Add((cost, depth, first));
        _firstVisit[key] = _visits.Count - 1;
        return true;
    }

    // True when the set was also met cheaper or in fewer actions, and no dearer or deeper.
    public bool IsBeaten(List<GoapCondition> conditions, int cost, int depth)
    {
        for (var i = _firstVisit.GetValueOrDefault(Key(conditions), -1); i >= 0; i = _visits[i].Next)
        {
            var visit = _visits[i];
            if (visit.Cost <= cost && visit.Depth <= depth && (visit.Cost < cost || visit.Depth < depth))
            {
                return true;
            }
        }

        return false;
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

            var bits = ((ulong)id << 32) | (uint)condition.Minimum;
            var most = Mix((ulong)(uint)condition.Maximum + 0x2545F4914F6CDD1D);
            key += new UInt128(Mix(bits + 0x9E3779B97F4A7C15 + most), Mix((bits ^ 0xD1B54A32D192ED03) + (most | 1) * 0xFF51AFD7ED558CCD));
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
