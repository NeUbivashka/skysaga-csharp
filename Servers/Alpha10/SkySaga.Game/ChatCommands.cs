using System.Globalization;
using System.Linq;
using SkySaga.Game.Database;
using SkySaga.Game.Managers.Player;

namespace SkySaga.Game;

public class ChatCommands(IWorldManager worldManager, PlayerConnectionManager playerConnectionManager)
{
    private const float EyeHeight = 1.6f;
    private const float LookRange = 64f;
    private const float LookStep = 0.25f;
    private const float FallbackDistance = 4f;
    private const int ChunkSize = 32;
    private const int MaxSpawnCount = 20;

    private static readonly ClientEquippedItemComponent.Slot[] ArmourSlots =
    [
        ClientEquippedItemComponent.Slot.Head,
        ClientEquippedItemComponent.Slot.Torso,
        ClientEquippedItemComponent.Slot.Legs,
        ClientEquippedItemComponent.Slot.Arms,
    ];

    private const float DefaultMentalStateRadius = 8f;

    public string Execute(PlayerConnection connection, string text)
    {
        var args = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);

        if (args.Length == 0)
            return Help();

        return args[0].ToLowerInvariant() switch
        {
            "help" => Help(),
            "heal" => Heal(connection),
            "kill" => Kill(connection),
            "tp" => Teleport(connection, args),
            "give" => Give(connection, args),
            "wearout" => WearOut(connection, args),
            "wear" => Wear(connection, args),
            "spawn" => Spawn(connection, args),
            "spawner" => Spawner(args),
            "ftue" => Ftue(connection, args),
            "visit" => Visit(connection, args),
            "where" => Where(connection),
            "adventure" => Adventure(connection, args),
            "quest" => Quest(connection, args),
            "time" => Time(args),
            "xp" => Experience(connection, args),
            "recipe" => LearnRecipe(connection, args),
            "mental" => MentalState(connection, args),
            "charge" => Charge(connection, args),
            "perk" => Perk(connection, args),
            "tree" => Tree(connection, args),
            "crack" => Crack(connection, args),
            "mail" => SendMail(connection, args),
            "amber" => Amber(connection, args),
            "place" => Place(connection, args),
            "wire" => Wire(connection, args),
            "remove" => Remove(connection, args),
            _ => $"Unknown command {args[0]}. {Help()}"
        };
    }

    private static string Help()
        => "Commands: !heal, !kill, !tp <x> <y> <z> [yaw], !give <item> [count] [material], !wear <armour set>, !wearout <percent left>, !spawn <creature> [count | x y z], !spawner <name> <spawn | despawn>, !ftue [done], !visit <player | home | hub>, !where, !adventure <name>, !quest <challenge>, !time [hh[:mm] | freeze | run], !xp <amount>, !recipe <name | all>, !mental <state> [radius], !charge <points>, !perk <entity action | clear>, !tree [type] [seed], !crack <health>, !mail <reward mail | item <item> [count] | text <words>>, !amber <item | claim>, !place <device> <x> <y> <z> [look yaw], !wire <from entity> <to entity> [input pin], !remove <entity | x y z>";

    private static string Amber(PlayerConnection connection, string[] args)
    {
        if (args.Length < 2)
            return "Usage: !amber <item | claim>";

        if (args[1].Equals("claim", StringComparison.OrdinalIgnoreCase))
        {
            MysteryBoxes.Claim(connection);
            return "Claimed.";
        }

        var crc = Util.ComputeCrc32(args[1]);
        var entityManager = connection.WorldManager.EntityManager;

        if (!connection.PlayerEntity.TryGetComponent<ClientInventoryComponent>(out var inventory)
            || inventory.InventoryEntityList.FirstOrDefault(id => entityManager.TryGetEntity(id, out var item)
                && item.TryGetComponent<InventoryItemComponent>(out var component) && component.InventorySlotData.Name == crc) is not (> 0 and var box))
            return $"No {args[1]} in the inventory.";

        MysteryBoxes.Open(connection, box);
        return connection.OpeningMysteryBox is { } opening ? $"Opening {opening.Box.Item}, {opening.Prizes.Count} prizes." : "Rejected.";
    }

    private static string SendMail(PlayerConnection connection, string[] args)
    {
        var sent = args switch
        {
            [_, "text", .. { Length: > 0 } words] => Mailbox.Send(connection, new Mail(Guid.NewGuid(), DateTimeOffset.UtcNow, words[0], string.Join(' ', words), "", Localised: false), []),
            [_, "item", var item, .. var rest] when ItemTable.IndexOf(item) != 0 => Mailbox.SendItem(connection, "SHOP_BUYBYMAIL_TITLE", "SHOP_BUYBYMAIL_BODY", Util.ComputeCrc32(item),
                rest.Length > 0 && int.TryParse(rest[0], out var count) ? Math.Clamp(count, 1, 999) : 1),
            [_, var name] when RewardMailTable.Names.Contains(name, StringComparer.OrdinalIgnoreCase) => Mailbox.SendReward(connection, name),
            _ => false
        };

        return sent ? "Mail sent." : $"Usage: !mail <reward mail | item <item> [count] | text <words>>. Reward mails: {string.Join(", ", RewardMailTable.Names)}";
    }

    private static string LearnRecipe(PlayerConnection connection, string[] args)
    {
        if (args.Length < 2 || !connection.PlayerEntity.TryGetComponent<RecipeBookComponent>(out var book))
            return "Usage: !recipe <name | all>";

        var all = args[1].Equals("all", StringComparison.OrdinalIgnoreCase);
        var recipes = all ? RecipeTable.All : RecipeTable.TryGetByName(args[1], out var recipe) ? [recipe] : [];

        if (recipes.Count == 0)
            return $"Unknown recipe {args[1]}.";

        var learned = recipes.Count(entry => book.Learn(entry.WireIndex, entry.Variants));

        return all ? $"Learned {learned} recipes." : $"Learned {recipes[0].Name}.";
    }

    private string MentalState(PlayerConnection connection, string[] args)
    {
        var state = args.Length < 2 ? -1 : Array.FindIndex(CharacterStateComponent.MentalStates, name => name.Equals(args[1], StringComparison.OrdinalIgnoreCase));
        var radius = DefaultMentalStateRadius;

        if (state < 0 || args.Length > 2 && !float.TryParse(args[2], CultureInfo.InvariantCulture, out radius))
            return $"Usage: !mental <{string.Join(" | ", CharacterStateComponent.MentalStates)}> [radius]";

        if (Combat.PositionOf(connection.PlayerEntity) is not Vector3 center)
            return "The player has no position.";

        var changed = 0;

        foreach (var entity in worldManager.EntityManager.Entities.ToList())
        {
            if (entity.Id == connection.PlayerEntity.Id
                || !entity.TryGetComponent<CharacterStateComponent>(out var characterState)
                || Combat.PositionOf(entity) is not Vector3 position
                || Vector3.Distance(center, position) > radius)
                continue;

            characterState.CharacterMentalStateId = (byte)state;
            changed++;
        }

        return $"{CharacterStateComponent.MentalStates[state]} set on {changed} creatures.";
    }

    private string Crack(PlayerConnection connection, string[] args)
    {
        if (args.Length < 2 || !int.TryParse(args[1], out var health))
            return "Usage: !crack <health>";

        var target = LookTarget(connection);
        var voxel = new Vector3Int((int)MathF.Floor(target.X), (int)MathF.Floor(target.Y) - 1, (int)MathF.Floor(target.Z));

        if (!IsSolid(voxel) || !VoxelTable.TryGet(RunActionListReceived.GetWorldVoxel(connection, voxel), out var stats))
            return "Look at a block";

        if (health < 1 || health >= stats.Durability)
            return $"Health must be 1..{stats.Durability - 1}";

        if (UpdateVoxelDamage.For(worldManager.Definition, voxel, health, 0) is not { } packet)
            return "This map size has no client id";

        worldManager.VoxelDamage[voxel] = stats.Durability - health;
        worldManager.VoxelRegeneration.TryRemove(voxel, out _);
        playerConnectionManager.BroadcastToAll(packet);

        return $"{voxel}: health {health}/{stats.Durability}, id 0x{packet.VoxelId:X8}";
    }

    private string Tree(PlayerConnection connection, string[] args)
    {
        var type = args.Length > 1 ? args[1] : "ForestTree";
        var seed = args.Length > 2 && int.TryParse(args[2], out var parsed) ? parsed : Random.Shared.Next();
        var target = LookTarget(connection);
        var root = new Vector3Int((int)MathF.Floor(target.X), (int)MathF.Floor(target.Y), (int)MathF.Floor(target.Z));

        if (!TreeTable.TryGet(type, out _))
            return $"Unknown tree type {type}. Types: {string.Join(", ", TreeTable.Names)}.";

        if (worldManager.SpawnTree(type, root, seed, fromMap: false) is not { } tree)
            return $"No room for {type} at {root}.";

        Broadcast(tree);

        return $"Grew {type} at {root} (seed {seed}).";
    }

    private static string Perk(PlayerConnection connection, string[] args)
    {
        if (args.Length < 2)
            return "Usage: !perk <entity action | clear>";

        if (args[1].Equals("clear", StringComparison.OrdinalIgnoreCase))
        {
            Perks.Clear(connection.PlayerEntity);
            return "Perks cleared.";
        }

        if (!PerkTable.TryGetAction(args[1], out _))
            return $"Unknown perk action {args[1]}.";

        Perks.Apply(connection.PlayerEntity, args[1]);

        return $"Applied {args[1]}.";
    }

    private static string Charge(PlayerConnection connection, string[] args)
    {
        if (args.Length < 2 || !float.TryParse(args[1], CultureInfo.InvariantCulture, out var value))
            return $"Usage: !charge <points>";

        if (!connection.PlayerEntity.TryGetComponent<ClientChargeBarComponent>(out var chargeBar))
            return "The player has no charge bar.";

        chargeBar.Gain(value, DateTime.UtcNow);

        return $"Charge {chargeBar.CurrentCharge / ClientChargeBarComponent.UnitsPerPoint:0.#} of {ChargeBarTable.Max}.";
    }

    private static string Experience(PlayerConnection connection, string[] args)
    {
        if (args.Length < 2 || !uint.TryParse(args[1], out var amount) || amount == 0)
            return "Usage: !xp <amount>";

        return JobExperience.Award(connection, amount) ? $"Gained {amount} XP." : "No XP was gained.";
    }

    private string Time(string[] args)
    {
        var timeOfDay = worldManager.EntityManager.Entities
            .Select(entity => entity.TryGetComponent<ClientTimeOfDayComponent>(out var component) ? component : null)
            .FirstOrDefault(component => component is not null);

        if (timeOfDay is null)
            return "The world has no time of day.";

        var now = RakNet.RakNet.GetTime();

        if (args.Length > 1)
        {
            switch (args[1].ToLowerInvariant())
            {
                case "freeze":
                    timeOfDay.SetFrozen(true, now);
                    break;
                case "run":
                    timeOfDay.SetFrozen(false, now);
                    break;
                default:
                    var parts = args[1].Split(':');

                    if (!float.TryParse(parts[0], CultureInfo.InvariantCulture, out var hours)
                        || parts.Length > 1 && !int.TryParse(parts[1], out _)
                        || hours < 0 || hours >= 24)
                        return "Usage: !time [hh[:mm] | freeze | run]";

                    var minutes = parts.Length > 1 ? int.Parse(parts[1]) : 0;

                    timeOfDay.SetTime((int)Math.Round((hours + minutes / 60f) / 24f * TimeOfDayComponent.DayLength), now);
                    break;
            }
        }

        var current = timeOfDay.CurrentTime(now) * 24f / TimeOfDayComponent.DayLength;
        var shown = TimeSpan.FromHours(current);

        return $"Time {shown.Hours:00}:{shown.Minutes:00}, {(timeOfDay.IsFrozen ? "frozen" : "running")}.";
    }

    private static string Heal(PlayerConnection connection)
    {
        if (!connection.PlayerEntity.TryGetComponent<ClientHealthComponent>(out var health))
            return "The player has no health.";

        health.Revive();

        return "Healed.";
    }

    private static string Kill(PlayerConnection connection)
    {
        if (!connection.PlayerEntity.TryGetComponent<ClientHealthComponent>(out var health))
            return "The player has no health.";

        health.Damage(int.MaxValue / 2, HealthComponent.DamageReasonDebug);

        return "Killed.";
    }

    private static string Teleport(PlayerConnection connection, string[] args)
    {
        if (args.Length < 4
            || !float.TryParse(args[1], CultureInfo.InvariantCulture, out var x)
            || !float.TryParse(args[2], CultureInfo.InvariantCulture, out var y)
            || !float.TryParse(args[3], CultureInfo.InvariantCulture, out var z))
            return "Usage: !tp <x> <y> <z> [yaw]";

        var position = new Vector3(x, y, z);

        var yaw = args.Length > 4 && float.TryParse(args[4], CultureInfo.InvariantCulture, out var degrees) ? degrees : connection.LookYaw;

        connection.Teleport(position, yaw);

        return $"Teleported to {position}.";
    }

    private string Give(PlayerConnection connection, string[] args)
    {
        if (args.Length < 2)
            return "Usage: !give <item> [count] [material | teach:<recipe variant, emote or box spec>]";

        var count = args.Length > 2 && int.TryParse(args[2], out var parsed) ? Math.Clamp(parsed, 1, 999) : 1;

        if (ItemTable.IndexOf(args[1]) == 0)
            return $"Unknown item {args[1]}.";

        uint?[]? materials = args.Length > 3 && !args[3].StartsWith("teach:") ? [Util.ComputeCrc32(args[3])] : null;
        uint? teachItem = args.Length > 3 && args[3].StartsWith("teach:") ? Util.ComputeCrc32(args[3]["teach:".Length..]) : null;

        if (TeacherItems.NeedsTeachItem(args[1]) && !TeacherItems.CanTeach(args[1], teachItem))
            return $"{args[1]} needs a valid teach:<name>.";

        if (!InventoryItems.Give(connection, Util.ComputeCrc32(args[1]), count, materials, teachItem))
            return "The inventory is full.";

        return $"Gave {count} x {args[1]}{(args.Length > 3 ? $" ({args[3]})" : "")}.";
    }

    private static string Wear(PlayerConnection connection, string[] args)
    {
        if (args.Length < 2 || !connection.PlayerEntity.TryGetComponent<ClientInventoryComponent>(out var inventory))
            return "Usage: !wear <armour set, for example Armour_Forest_Royalist_Heavy_1>";

        var worn = 0;

        foreach (var slot in ArmourSlots)
        {
            var name = $"{args[1]}_{slot}";
            var before = inventory.InventoryEntityList;

            if (ItemTable.IndexOf(name) == 0 || !InventoryItems.Give(connection, Util.ComputeCrc32(name), 1))
                continue;

            List<int> list = [.. inventory.InventoryEntityList];
            var given = Enumerable.Range(0, list.Count).First(position => list[position] != before[position]);
            (list[given], list[(int)slot]) = (list[(int)slot], list[given]);
            inventory.InventoryEntityList = list;
            worn++;
        }

        connection.PlayerInitializer.EquipArmour(connection.PlayerEntity);

        return worn == 0 ? $"No armour set {args[1]}, or the inventory is full." : $"Wearing {worn} pieces of {args[1]}.";
    }

    private static string WearOut(PlayerConnection connection, string[] args)
    {
        if (args.Length < 2 || !int.TryParse(args[1], out var percent) || !connection.PlayerEntity.TryGetComponent<ClientInventoryComponent>(out var inventory))
            return "Usage: !wearout <percent of durability left on every item>";

        var worn = 0;

        foreach (var id in inventory.InventoryEntityList)
        {
            if (!connection.WorldManager.EntityManager.TryGetEntity(id, out var item) || !item.TryGetComponent<ClientDurabilityComponent>(out var durability))
                continue;

            durability.Durability = (uint)(durability.DurabilityMax * Math.Clamp(percent, 0, 100) / 100L);
            worn++;
        }

        return $"{worn} items are at {percent}%.";
    }

    private string Spawn(PlayerConnection connection, string[] args)
    {
        if (args.Length < 2)
            return "Usage: !spawn <creature> [count | x y z]";

        var coordinates = args[2..].Select(arg => float.TryParse(arg, CultureInfo.InvariantCulture, out var number) ? number : (float?)null).OfType<float>().ToArray();
        var count = args.Length == 3 && coordinates.Length == 1 ? Math.Clamp((int)coordinates[0], 1, MaxSpawnCount) : 1;
        var position = coordinates.Length == 3 ? new Vector3(coordinates[0], coordinates[1], coordinates[2]) : LookTarget(connection);

        for (var i = 0; i < count; i++)
        {
            var entities = worldManager.SpawnCreature(args[1], position + new Vector3(i % 3, 0, i / 3));

            if (entities.Count == 0)
                return $"Unknown creature {args[1]}.";

            foreach (var entity in entities)
                Broadcast(entity);
        }

        return $"Spawned {count} x {args[1]} at {position} (yaw {connection.LookYaw:0}, pitch {connection.LookPitch:0}).";
    }

    private string Place(PlayerConnection connection, string[] args)
    {
        if (args.Length < 5 || !int.TryParse(args[2], out var x) || !int.TryParse(args[3], out var y) || !int.TryParse(args[4], out var z)
            || !DeviceTable.TryGet(Util.ComputeCrc32(args[1]), out var device))
            return "Usage: !place <device> <x> <y> <z> [look yaw]";

        var yaw = args.Length > 5 && float.TryParse(args[5], CultureInfo.InvariantCulture, out var parsed) ? parsed : 0f;
        var itemCrc = Util.ComputeCrc32(args[1]);
        var owner = connection.PlayerEntity.TryGetComponent<ClientOwnerComponent>(out var playerOwner) ? playerOwner.Owner : null;
        var entities = worldManager.PlaceDevice(itemCrc, device, new Vector3Int(x, y, z), Vector3.UnitY, new Vector3(x + 0.5f, y, z + 0.5f), yaw, owner,
            MaterialTable.TryGet(itemCrc, out var materials) ? [.. materials] : []);

        foreach (var entity in entities)
            Broadcast(entity);

        return entities.Count == 0 ? $"No room for {args[1]} at {x} {y} {z}." : $"Placed {args[1]}#{entities[^1].Id}.";
    }

    private string Remove(PlayerConnection connection, string[] args)
    {
        if (args.Length is not (2 or 4) || args[1..].Any(arg => !int.TryParse(arg, out _)))
            return "Usage: !remove <entity | x y z>";

        var numbers = args[1..].Select(int.Parse).ToArray();
        var entity = numbers.Length == 1
            ? worldManager.EntityManager.TryGetEntity(numbers[0], out var found) ? found : null
            : worldManager.EntityManager.Entities.FirstOrDefault(candidate => DeviceTable.TryGetByEntity(candidate.Name, out _)
                && Combat.PositionOf(candidate) is Vector3 position
                && (int)MathF.Floor(position.X) == numbers[0] && (int)MathF.Floor(position.Y) == numbers[1] && (int)MathF.Floor(position.Z) == numbers[2]);

        return entity is not null && ResourcePickups.RemoveDevice(connection, entity, placedOnly: true)
            ? $"Removed {entity.Name}#{entity.Id}."
            : "No placed device there.";
    }

    private string Wire(PlayerConnection connection, string[] args)
    {
        if (args.Length < 3 || !uint.TryParse(args[1], out var source) || !uint.TryParse(args[2], out var target))
            return "Usage: !wire <from entity> <to entity> [input pin]";

        var pin = args.Length > 3 && uint.TryParse(args[3], out var parsed) ? parsed : 0;
        worldManager.Logic.AddWire(connection, new LogicNetworkConnection { SourceEntityId = source, TargetEntityId = target, InputPin = pin }, 0);

        return $"Wire {source} -> {target}:{pin} requested.";
    }

    private static string Adventure(PlayerConnection connection, string[] args)
    {
        if (connection.CharacterId is not { } characterId || args.Length < 2)
            return "Usage: !adventure <name>";

        if (AdventureRotation.Find(args[1]) is not { } spec)
            return $"Unknown adventure {args[1]}.";

        WorldTravel.Request(connection, characterId, "!adventure", owner => WorldStore.Instance(SkySaga.Data.Entities.WorldKind.Adventure, owner, spec));
        return $"Travelling to {args[1]}.";
    }

    private static string Where(PlayerConnection connection)
        => connection.PlayerEntity.TryGetComponent<SmoothedTransformComponent>(out var transform)
            ? string.Create(CultureInfo.InvariantCulture, $"{connection.WorldManager.Info.Kind} {transform.Position.X:0.00} {transform.Position.Y:0.00} {transform.Position.Z:0.00} yaw {transform.YawDegrees:0}")
            : "Unknown position.";

    private static string Visit(PlayerConnection connection, string[] args)
    {
        if (connection.CharacterId is not { } characterId || args.Length < 2)
            return "Usage: !visit <player | home | hub>";

        WorldInfo? destination = args[1].ToLowerInvariant() switch
        {
            "home" => WorldStore.HomeIsland(characterId),
            "hub" => WorldStore.Hub(),
            _ => connection.Server.Worlds.Loaded.FirstOrDefault(world => world.Connections.GetAllConnections()
                .Any(other => string.Equals(other.CharacterName, args[1], StringComparison.OrdinalIgnoreCase)))?.Info
        };

        if (destination is null)
            return $"{args[1]} is not online.";

        if (!destination.CanVisit(characterId))
            return $"{args[1]} is in a world you may not visit.";

        WorldTravel.Request(connection, characterId, "!visit", _ => destination);
        return $"Travelling to {destination.Kind}.";
    }

    private static string Ftue(PlayerConnection connection, string[] args)
    {
        if (connection.CharacterId is not { } characterId)
            return "No character.";

        if (args is [_, var action] && action.Equals("done", StringComparison.OrdinalIgnoreCase))
        {
            JobChallenges.FinishOldCity(connection, skipped: true);
            WorldTravel.Request(connection, characterId, "!ftue done", owner => WorldStore.Instance(SkySaga.Data.Entities.WorldKind.CharacterCreation, owner));
            return "FTUE marked as completed. Travelling to character creation.";
        }

        JobChallenges.RestartOldCity(connection);
        WorldTravel.Request(connection, characterId, "!ftue", owner => WorldStore.Instance(SkySaga.Data.Entities.WorldKind.Ftue, owner));

        return "FTUE quests reset. Travelling to a new FTUE world.";
    }

    private static string Quest(PlayerConnection connection, string[] args)
    {
        if (args.Length < 2 || !JobChallengeTable.TryGet(args[1], out var challenge))
            return "Usage: !quest <challenge name>";

        JobChallengeProgress.Finish(connection, challenge);

        return $"Completed {challenge.Name}.";
    }

    private string Spawner(string[] args)
        => args is [_, var name, var action] && action.ToLowerInvariant() is "spawn" or "despawn"
            ? worldManager.TriggerEntitySpawner(name, action.Equals("spawn", StringComparison.OrdinalIgnoreCase))
            : "Usage: !spawner <name> <spawn | despawn>";

    private Vector3 LookTarget(PlayerConnection connection)
    {
        var origin = connection.PlayerEntity.TryGetComponent<SmoothedTransformComponent>(out var transform)
            ? transform.Position + new Vector3(0, EyeHeight, 0)
            : Vector3.Zero;

        var yaw = connection.LookYaw * MathF.PI / 180f;
        var pitch = connection.LookPitch * MathF.PI / 180f;
        var direction = new Vector3(MathF.Cos(pitch) * MathF.Sin(yaw), -MathF.Sin(pitch), MathF.Cos(pitch) * MathF.Cos(yaw));

        for (var distance = LookStep; distance <= LookRange; distance += LookStep)
        {
            var point = origin + direction * distance;
            var voxel = new Vector3Int((int)MathF.Floor(point.X), (int)MathF.Floor(point.Y), (int)MathF.Floor(point.Z));

            if (voxel.Y >= 0 && IsSolid(voxel))
                return new Vector3(voxel.X + 0.5f, voxel.Y + 1, voxel.Z + 0.5f);
        }

        var ahead = origin + new Vector3(direction.X, 0, direction.Z) * FallbackDistance;

        return new Vector3(ahead.X, origin.Y - EyeHeight, ahead.Z);
    }

    private bool IsSolid(Vector3Int voxel)
    {
        var chunk = new Vector3Int(FloorDiv(voxel.X), FloorDiv(voxel.Y), FloorDiv(voxel.Z));
        var local = new Vector3Int(voxel.X - chunk.X * ChunkSize, voxel.Y - chunk.Y * ChunkSize, voxel.Z - chunk.Z * ChunkSize);

        return worldManager.ChunkManager.TryGetChunk(chunk, out _) && worldManager.ChunkManager.GetVoxel(chunk, local) != WorldChunk.Air;
    }

    private static int FloorDiv(int value) => (int)MathF.Floor(value / (float)ChunkSize);

    private void Broadcast(Entity entity)
        => playerConnectionManager.BroadcastToAll(new EntityAdd
        {
            Id = entity.Id,
            NameHash = Util.ComputeCrc32(entity.Name),
            SyncData = entity.GetSyncData(newEntity: true)
        });
}
