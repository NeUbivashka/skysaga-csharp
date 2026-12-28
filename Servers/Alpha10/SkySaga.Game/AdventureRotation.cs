using System.Linq;
using SkySaga.Game.Packets;

namespace SkySaga.Game;

public static class AdventureRotation
{
    private const uint ScheduleStart = 17169;
    private const int AdventureSlot = 2;
    private const string QuestAdventure = "Adventure";
    private const string BonusWorld = "BonusWorld";

    private sealed record Card(string Adventure, uint[] Searchable, uint Cost, string AdventureType, string FeatureName);

    private static readonly Lazy<List<Card>> Cards = new(() => [.. Read("AdventureRotation.txt").Select(Parse)]);

    private static readonly Lazy<List<List<Card>>> Schedule = new(() =>
        [.. Read("AdventureSchedule.txt").GroupBy(parts => int.Parse(parts[0]), parts => Parse(parts[1..])).OrderBy(day => day.Key).Select(day => day.ToList())]);

    private static IEnumerable<string[]> Read(string file)
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Data", file);

        return File.Exists(path) ? File.ReadLines(path).Select(line => line.Split(' ', StringSplitOptions.RemoveEmptyEntries)).Where(parts => parts.Length >= 18) : [];
    }

    private static Card Parse(string[] parts)
        => new(parts[0], [.. parts[1..15].Select(uint.Parse)], uint.Parse(parts[15]), parts[16] == "-" ? string.Empty : parts[16], parts[17]);

    private static Card? CardOf(uint adventureIndex) => Cards.Value.FirstOrDefault(card => card.Searchable[AdventureSlot] == adventureIndex);

    private static MapSpec Spec(Card card, Random random)
    {
        uint[] searchable = [.. card.Searchable];
        var seed = (uint)random.Next();

        if (searchable[MapSpec.MapSizeSlot] == 0 && MapSettings.MapSizesOf(searchable[MapSpec.MapSizeSlot - 1]) is { Count: > 0 } sizes)
            searchable[MapSpec.MapSizeSlot] = sizes[random.Next(sizes.Count)];

        return new MapSpec { Searchable = searchable, AdventureType = card.AdventureType, Seed = seed, FeatureName = card.FeatureName, NonSearchableIndex = card.Cost };
    }

    private static List<MapSpec> Specs(uint day)
    {
        var random = new Random((int)day);
        var scheduled = Schedule.Value.Count == 0 ? [] : Schedule.Value[(int)((day - ScheduleStart) % (uint)Schedule.Value.Count)];

        return [.. scheduled.Where(card => card.AdventureType != BonusWorld)
            .Concat(Cards.Value.Where(card => card.AdventureType != QuestAdventure))
            .Select(card => Spec(card, random))];
    }

    public static MapSpec? Find(string adventure)
        => Cards.Value.FirstOrDefault(card => card.Adventure.Equals(adventure, StringComparison.OrdinalIgnoreCase)) is { } card
            ? Spec(card, Random.Shared) : null;

    public static MapSpec? Offered(MapSpec spec)
    {
        var today = JobChallenges.RefreshIndex(DateTime.UtcNow);

        return Specs(today).Concat(Specs(today - 1)).FirstOrDefault(card => card.Seed == spec.Seed && card.Searchable.SequenceEqual(spec.Searchable))
            ?? (CardOf(spec.Searchable[AdventureSlot]) is { AdventureType: QuestAdventure } card ? Spec(card, Random.Shared) : null);
    }

    public static SetMapRotationList Current() => new()
    {
        Specs = Specs(JobChallenges.RefreshIndex(DateTime.UtcNow)),
        Unnamed = (uint)(DateTime.UtcNow.Date.AddDays(1) - DateTime.UnixEpoch).TotalSeconds
    };
}
