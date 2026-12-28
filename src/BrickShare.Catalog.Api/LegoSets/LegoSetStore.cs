using System.Collections.Concurrent;

namespace BrickShare.Catalog.Api.LegoSets;

public sealed class LegoSetStore
{
    private readonly ConcurrentDictionary<string, LegoSet> _sets = new();

    public bool TryAdd(LegoSet set) =>
        _sets.TryAdd(set.Number, set);

    public LegoSet? Find(string number) =>
        _sets.GetValueOrDefault(number);
}