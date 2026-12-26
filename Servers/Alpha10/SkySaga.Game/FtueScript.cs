using System.Linq;
using System.Text.Json;
using SkySaga.Game.Managers.Player;

namespace SkySaga.Game;

public sealed record FtueSequence(string Name, List<string> Actions);

public sealed record FtueNarrative(string Name, List<string> Actions, bool ResetsOnWorldLoad);

public sealed record FtueNarrativeList(string Name, List<string> Narratives, List<string> CompleteOnceSeen, List<string> Actions);

public sealed record FtueProximity(List<string> Enter, List<string> First);

public sealed record FtueAction(
    string Category,
    string? Challenge,
    string? Spawner,
    bool Spawn,
    string? Item,
    string? Checkpoint,
    List<string>? Items,
    string? Sequence,
    string? Entity,
    List<string>? Nested);

public sealed record FtueData(
    List<FtueSequence> Sequences,
    List<FtueNarrative> Narratives,
    List<FtueNarrativeList> Lists,
    Dictionary<string, FtueProximity> Proximity,
    Dictionary<string, FtueAction> Actions);

public static class FtueScript
{
    private static readonly Lazy<FtueData> Data = new(Load);

    private static FtueData Load()
    {
        var path = Path.Combine(AppContext.BaseDirectory, "Data", "FtueScript.json");

        return File.Exists(path)
            ? JsonSerializer.Deserialize<FtueData>(File.ReadAllText(path), new JsonSerializerOptions { PropertyNameCaseInsensitive = true })!
            : new FtueData([], [], [], [], []);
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

    public static bool TryGetProximity(string name, out FtueProximity proximity)
        => Data.Value.Proximity.TryGetValue(name, out proximity!);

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
            case "TriggerEntitySpawner" when action.Item is { } item:
                if (world.AreaPosition(action.Spawner!) is { } position)
                    ResourcePickups.SpawnAt(connection, Util.ComputeCrc32(item), 1, position);
                else
                    Console.WriteLine($"[FtueScript] {name}: the map has no {action.Spawner}");
                break;
            case "TriggerEntitySpawner":
                Console.WriteLine($"[FtueScript] {name}: {world.TriggerEntitySpawner(action.Spawner!, action.Spawn)}");
                break;
            case "SetCheckpoint":
                if (connection.CharacterId is { } character && Find(world, action.Checkpoint!) is { } checkpoint)
                    world.SetCheckpoint(character, checkpoint);
                break;
            case "GiveLoadout":
                foreach (var resource in action.Items ?? [])
                    Console.WriteLine($"[FtueScript] {name}: {resource} {(InventoryItems.Give(connection, Util.ComputeCrc32(resource), 1, []) ? "given" : "lost: inventory full")}");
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

        if (entity != connection.PlayerEntity)
            Run(connection, Data.Value.Sequences[index].Actions, entity);
    }

    public static void AreasMoved(PlayerConnection connection, Vector3 position)
    {
        var world = connection.WorldManager;

        foreach (var area in world.Areas)
        {
            var inside = position.X >= area.Min.X && position.X <= area.Max.X
                && position.Y >= area.Min.Y && position.Y <= area.Max.Y
                && position.Z >= area.Min.Z && position.Z <= area.Max.Z;

            if (!inside)
            {
                connection.InsideAreas.Remove(area.Name);
                continue;
            }

            JobChallengeProgress.EnteredArea(connection, area.Name);

            if (area.Name == WorldManager.PressurePad)
                world.OpenPressurePadDoors(connection);

            if (!connection.InsideAreas.Add(area.Name) || !TryGetProximity(area.Name, out var proximity))
                continue;

            Console.WriteLine($"[FtueScript] entered {area.Name}");

            if (world.FirstAreaEntry(area.Name))
                Run(connection, proximity.First);

            Run(connection, proximity.Enter);
        }
    }
}
