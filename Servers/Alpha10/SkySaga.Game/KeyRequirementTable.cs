using System.Linq;

namespace SkySaga.Game;

public sealed record KeyItem(string Item, string? Material, int Count, bool Consumed)
{
    public uint Crc { get; } = Util.ComputeCrc32(Item);
}

public sealed record KeyRequirement(string Scope, List<KeyItem> Items);

public static class KeyRequirementTable
{
    private sealed record Tables(Dictionary<string, KeyRequirement> Requirements, Dictionary<string, string> Entities);

    private static readonly Lazy<Tables> Data = new(() => JsonSerializer.Deserialize<Tables>(
        File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Data", "KeyRequirements.json")))!);

    private static readonly Lazy<Dictionary<uint, KeyRequirement>> ByCrc = new(()
        => Data.Value.Requirements.ToDictionary(entry => Util.ComputeCrc32(entry.Key), entry => entry.Value));

    public static uint? LockOf(string entity) => Data.Value.Entities.TryGetValue(entity, out var name) ? Util.ComputeCrc32(name) : null;

    public static KeyRequirement? Find(uint crc) => ByCrc.Value.GetValueOrDefault(crc);
}
