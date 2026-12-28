using System.Linq;
using System.Text.Json;
using SkySaga.Game.Managers.Player;

namespace SkySaga.Game;

public sealed record FtueLoadoutItem(string Resource, List<string> Materials, string? Slot);

public sealed record FtueSequence(string Name, List<string> Actions);

public sealed record FtueNarrative(string Name, List<string> Actions, bool ResetsOnWorldLoad);

public sealed record FtueNarrativeList(string Name, List<string> Narratives, List<string> CompleteOnceSeen, List<string> Actions);

public sealed record FtueProximity(List<string> Enter, List<string> First, Dictionary<string, float>? Delays);

public sealed record DelayedFtueAction(DateTime Due, IWorldManager World, string Action);

public sealed record FtueAction(
    string Category,
    string? Challenge,
    string? Spawner,
    bool Spawn,
    string? Item,
    string? Material,
    string? Checkpoint,
    List<FtueLoadoutItem>? Items,
    string? Sequence,
    string? Entity,
    List<string>? Nested,
    bool OnSource,
    FtueBlast? Blast,
    string? Client,
    string? Slot,
    string? Condition,
    bool Invert,
    List<string>? Otherwise);

public sealed record FtueBlast(
    string Effect,
    float Range,
    float Duration,
    float OffsetY,
    bool DamageFalloff,
    bool DigFalloff,
    string? Attack,
    float Dig,
    bool DigGround,
    bool DigCovered);

public sealed record FtueData(
    List<FtueSequence> Sequences,
    List<FtueNarrative> Narratives,
    List<FtueNarrativeList> Lists,
    Dictionary<string, FtueProximity> Proximity,
    Dictionary<string, float> Ranges,
    Dictionary<string, FtueAction> Actions);

public static class FtueScript
{
    private const float BodyRadius = 0.4f;
    private const float BodyHeight = 1.8f;

    private static readonly Lazy<FtueData> Data = new(Load);

    private static readonly Lazy<HashSet<uint>> TutorialItems = new(() =>
    [
        .. Data.Value.Actions.Where(entry => entry.Key.StartsWith("OldCity"))
            .SelectMany(entry => (entry.Value.Items ?? []).Select(item => item.Resource).Append(entry.Value.Item))
            .OfType<string>().Select(item => Util.ComputeCrc32(item)),
    ]);

    private static FtueData Load()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Data", "FtueScript.json");

        return File.Exists(path)
            ? JsonSerializer.Deserialize<FtueData>(File.ReadAllText(path), new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!
            : new FtueData([], [], [], [], [], []);
    }

    public static uint SequenceWireMax => (uint)Data.Value.Sequences.Count;

    public static uint NarrativeWireMax => (uint)Data.Value.Narratives.Count;

    public static uint ListWireMax => (uint)Data.Value.Lists.Count;

    public static FtueSequence? Sequence(int wireIndex)
        => wireIndex >= 1 && wireIndex <= Data.Value.Sequences.Count ? Data.Value.Sequences[wireIndex - 1] : null;

    public static FtueNarrative? Narrative(int wireIndex)
        => wireIndex >= 1 && wireIndex <= Data.Value.Narratives.Count ? Data.Value.Narratives[wireIndex - 1] : null;

    public static FtueNarrativeList? List(int wireIndex)
        => wireIndex >= 1 && wireIndex <= Data.Value.Lists.Count ? Data.Value.Lists[wireIndex - 1] : null;

    public static int NarrativeWireIndex(string name) => Data.Value.Narratives.FindIndex(narrative => narrative.Name == name) + 1;

    public static bool ResetsOnWorldLoad(string narrative) => Data.Value.Narratives.Any(entry => entry.Name == narrative && entry.ResetsOnWorldLoad);

    public static FtueNarrativeList? List(string name) => Data.Value.Lists.FirstOrDefault(list => list.Name == name);

    public static string? AdventureListOf(string adventure, string npc)
    {
        var prefix = adventure + "_NPC_";

        return Data.Value.Lists.Find(list => list.Name.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
            && npc.Contains(list.Name[prefix.Length..], StringComparison.OrdinalIgnoreCase))?.Name;
    }

    public static bool TryGetProximity(string name, out FtueProximity proximity)
        => Data.Value.Proximity.TryGetValue(name, out proximity!);

    public static float RangeOf(string entity) => Data.Value.Ranges.GetValueOrDefault(entity);

    private static void GiveLoadoutItem(PlayerConnection connection, string action, FtueLoadoutItem item)
    {
        var crc = Util.ComputeCrc32(item.Resource);
        var given = InventoryItems.Give(connection, crc, 1, [.. item.Materials.Select(material => (uint?)Util.ComputeCrc32(material))]);

        Console.WriteLine($"[FtueScript] {action}: {item.Resource} {(given ? "given" : "lost: inventory full")}");

        if (given && Enum.TryParse<ClientEquippedItemComponent.Slot>(item.Slot, out var location) && InventoryItems.SlotOf(connection, crc) is { } slot)
            Packets.RequestEquipInventoryItem.Equip(connection, (int)location, slot);
    }

    public static bool IsTutorialItem(uint itemCrc)
        => TutorialItems.Value.Contains(itemCrc);

    public static bool Knows(string action) => Data.Value.Actions.ContainsKey(action);

    public static void Run(PlayerConnection connection, IEnumerable<string> actions, Entity? target = null)
    {
        foreach (var action in actions)
            Run(connection, action, target);
    }

    private static void Run(PlayerConnection connection, string name, Entity? target)
    {
        if (!Data.Value.Actions.TryGetValue(name, out var action))
        {
            Console.WriteLine($"[FtueScript] {name}: not in the script, skipped");
            return;
        }

        var world = connection.WorldManager;

        switch (action.Category)
        {
            case "UnlockJobChallengeAction" when action.Challenge is { } challengeName && JobChallengeTable.TryGet(challengeName, out var challenge):
                JobChallenges.Start(connection, challenge);
                break;
            case "TriggerEntitySpawner" when action.OnSource:
                Console.WriteLine($"[FtueScript] {name}: {(target is null ? "no source entity" : world.TriggerMarkerSpawn(target))}");
                break;
            case "TriggerAreaOfEffect" when action.Blast is { } blast && (target ?? connection.PlayerEntity) is { } source:
                connection.Ai.Devices.Explode(source, blast);
                break;
            case "RunMeandrosAction" when action.Client is { } clientAction:
                connection.Send(new RunMeandrosActions { ActionListId = Util.ComputeCrc32(clientAction), EntityId = (target ?? connection.PlayerEntity).Id });
                break;
            case "TriggerEntitySpawner" when action.Item is { } item:
                if (world.AreaPosition(action.Spawner!) is { } position)
                    ResourcePickups.SpawnPlaced(connection, Util.ComputeCrc32(item), position, action.Material);
                else
                    Console.WriteLine($"[FtueScript] {name}: the map has no {action.Spawner}");
                break;
            case "TriggerEntitySpawner":
                Console.WriteLine($"[FtueScript] {name}: {world.TriggerEntitySpawner(action.Spawner!, action.Spawn)}");
                break;
            case "Unequip" when Enum.TryParse<ClientEquippedItemComponent.Slot>(action.Slot, out var slot):
                Packets.RequestUnEquipInventoryItem.Unequip(connection, (int)slot);
                break;
            case "ConditionalAction" when action.Condition is { } condition:
                Run(connection, (JobChallenges.Holds(connection, condition) != action.Invert ? action.Nested : action.Otherwise) ?? [], target);
                break;
            case "SetCheckpoint":
                if (connection.CharacterId is { } character && Find(world, action.Checkpoint!) is { } checkpoint)
                    world.SetCheckpoint(character, checkpoint);
                break;
            case "GiveLoadout":
                foreach (var item in action.Items ?? [])
                    GiveLoadoutItem(connection, name, item);
                break;
            case "TriggerAnimSequence":
                StartSequence(connection, action.Sequence!, target ?? connection.PlayerEntity);
                break;
            case "RunActionListOnEntitiesAction":
                var targets = action.Entity is { Length: > 0 } entityName
                    ? world.EntityManager.Entities.Where(entity => entity.Name.Equals(entityName, StringComparison.OrdinalIgnoreCase)).ToList()
                    : [];

                foreach (var entity in targets)
                    Run(connection, action.Nested ?? [], entity);
                break;
            default:
                Console.WriteLine($"[FtueScript] {name}: {action.Category} is not implemented, skipped");
                break;
        }
    }

    private static Entity? Find(IWorldManager world, string entityName)
        => world.EntityManager.Entities.FirstOrDefault(entity => entity.Name.Equals(entityName, StringComparison.OrdinalIgnoreCase));

    private static void StartSequence(PlayerConnection connection, string sequenceName, Entity entity)
    {
        var index = Data.Value.Sequences.FindIndex(sequence => sequence.Name == sequenceName);

        if (index < 0)
            return;

        var starting = new BitStream();
        starting.WritePacketId(PacketId.AnimationSequenceStarting);
        starting.WriteFullWidthUInt32((uint)entity.Id);
        starting.WriteRanged((uint)index + 1, SequenceWireMax);
        connection.Send(starting);

        Console.WriteLine($"[FtueScript] sequence {sequenceName} started on {entity.Name}#{entity.Id}");
    }

    public static void AreasMoved(PlayerConnection connection, Vector3 position)
    {
        var world = connection.WorldManager;

        foreach (var area in world.Areas)
        {
            var inside = position.X + BodyRadius >= area.Min.X && position.X - BodyRadius <= area.Max.X
                && position.Y + BodyHeight >= area.Min.Y && position.Y <= area.Max.Y
                && position.Z + BodyRadius >= area.Min.Z && position.Z - BodyRadius <= area.Max.Z;

            if (!inside)
            {
                connection.InsideAreas.Remove(area.Name);
                continue;
            }

            JobChallengeProgress.EnteredArea(connection, area.Name);

            if (!connection.InsideAreas.Add(area.Name) || !TryGetProximity(area.Name, out var proximity))
                continue;

            Console.WriteLine($"[FtueScript] entered {area.Name}");

            if (world.FirstAreaEntry(area.Name))
                RunDelayed(connection, proximity.First, proximity.Delays);

            RunDelayed(connection, proximity.Enter, proximity.Delays);
        }
    }

    private static void RunDelayed(PlayerConnection connection, IEnumerable<string> actions, Dictionary<string, float>? delays)
    {
        foreach (var action in actions)
        {
            if (delays?.GetValueOrDefault(action) is > 0 and var delay)
                connection.DelayedFtueActions.Add(new DelayedFtueAction(DateTime.UtcNow.AddSeconds(delay), connection.WorldManager, action));
            else
                Run(connection, action, null);
        }
    }

    public static void Tick(PlayerConnection connection)
    {
        if (connection.DelayedFtueActions.Count == 0)
            return;

        var now = DateTime.UtcNow;
        var due = connection.DelayedFtueActions.Where(entry => entry.Due <= now).ToList();
        connection.DelayedFtueActions.RemoveAll(entry => entry.Due <= now);

        foreach (var entry in due.Where(entry => entry.World == connection.WorldManager))
            Run(connection, entry.Action, null);
    }
}
