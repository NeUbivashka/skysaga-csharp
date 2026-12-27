using System.Globalization;
using System.Linq;
using SkySaga.Data.Entities;

namespace SkySaga.Game.Managers.World;

public sealed record DayClock(double Hours, bool IsFixed, double CycleMinutes)
{
    private const int PresetSlot = 8;
    private const int PresetListSlot = 9;

    private static readonly DayClock Default = new(10, false, 30);

    private static readonly Lazy<Dictionary<(string Kind, string Name), string[]>> Rows = new(() =>
        File.ReadLines(Path.Combine(AppContext.BaseDirectory, "Data", "TimeOfDay.txt"))
            .Where(line => line.Length > 0 && line[0] != '#')
            .Select(line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries))
            .ToDictionary(parts => (parts[0], parts[1]), parts => parts[2..]));

    public static DayClock For(WorldKind kind, MapSpec spec)
    {
        var adventure = MapSettings.AdventureOf(spec) is { } name ? Rows.Value.GetValueOrDefault(("adventure", name)) : null;
        var preset = kind == WorldKind.Adventure ? PresetOf(MapSettings.NameOf("TimeOfDayPresets", spec, PresetSlot), MapSettings.NameOf("TimeOfDayPresetLists", spec, PresetListSlot), spec.Seed) : null;
        preset ??= adventure is null ? null : PresetOf(adventure[0], adventure[1], spec.Seed);

        if (preset is null || !Rows.Value.TryGetValue(("preset", preset), out var time))
            return Default;

        var cycle = adventure is not null && adventure[2] != "-" ? adventure[2] : Rows.Value.GetValueOrDefault(("biome", MapSettings.BiomeOf(spec)))?[0];

        return new DayClock(Number(time[1]), time[0] == "1", cycle is null ? Default.CycleMinutes : Number(cycle));
    }

    private static string? PresetOf(string? preset, string? list, uint seed)
    {
        if (preset is not null and not "-")
            return preset;

        if (list is null || !Rows.Value.TryGetValue(("list", list), out var entries))
            return null;

        var weighted = entries.Select(entry => entry.Split(':')).Select(parts => (Preset: parts[0], Frequency: uint.Parse(parts[1]))).ToList();
        var roll = seed % (uint)weighted.Sum(entry => entry.Frequency);

        foreach (var (name, frequency) in weighted)
        {
            if (roll < frequency)
                return name;

            roll -= frequency;
        }

        return null;
    }

    private static double Number(string text) => double.Parse(text, CultureInfo.InvariantCulture);
}
