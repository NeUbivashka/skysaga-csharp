using System.Collections.Concurrent;

namespace SkySaga.Data;

public sealed record MapSpecInfo(string Name, int TotalValue, string RootFeature, string[] Searchable)
{
    public string Biome => Searchable[0];
    public string Adventure => Searchable[2];
}

public sealed record HomeIslandDeed(MapSpecInfo Spec, string Template, string Name);

public sealed class MapSpecCatalog
{
    private const int SearchableCount = 14;
    private const string DefaultBiome = "Forest";

    private static readonly ConcurrentDictionary<string, MapSpecCatalog> Loaded = new();

    private readonly Dictionary<string, MapSpecInfo> _specs = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, string> _guildIslands = new(StringComparer.OrdinalIgnoreCase);

    private readonly Dictionary<string, HomeIslandDeed> _homeIslands = new(StringComparer.OrdinalIgnoreCase);

    public static MapSpecCatalog For(string dataDirectory) => Loaded.GetOrAdd(dataDirectory, directory => new MapSpecCatalog(directory));

    private MapSpecCatalog(string dataDirectory)
    {
        foreach (var line in File.ReadLines(Path.Combine(dataDirectory, "MapSpecs.txt")))
        {
            var parts = line.Split(' ', StringSplitOptions.RemoveEmptyEntries);

            if (parts is ["InitialGuildIsland", var biome, var spec])
                _guildIslands[biome] = spec;
            else if (parts is ["InitialHomeIsland", var first])
                InitialHomeIsland = _homeIslands[first];
            else if (parts is ["HomeIslandDeed", var deed, var template, .. var name])
                _homeIslands[deed] = new HomeIslandDeed(_specs[deed], template, string.Join(' ', name));
            else if (parts.Length == SearchableCount + 3)
                _specs[parts[0]] = new MapSpecInfo(parts[0], int.Parse(parts[1]), parts[2], [.. parts[3..].Select(part => part == "-" ? "" : part)]);
        }
    }

    public IEnumerable<MapSpecInfo> All => _specs.Values;

    public IEnumerable<string> GuildIslandBiomes => _guildIslands.Keys;

    public IEnumerable<MapSpecInfo> GuildIslands => _guildIslands.Values.Select(name => _specs[name]);

    public HomeIslandDeed InitialHomeIsland { get; } = null!;

    public IEnumerable<HomeIslandDeed> HomeIslands => _homeIslands.Values;

    public MapSpecInfo? Find(string? name) => name is not null && _specs.TryGetValue(name, out var spec) ? spec : null;

    public MapSpecInfo InitialGuildIsland(string? biome)
        => _specs[_guildIslands.GetValueOrDefault(biome ?? DefaultBiome) ?? _guildIslands[DefaultBiome]];
}
