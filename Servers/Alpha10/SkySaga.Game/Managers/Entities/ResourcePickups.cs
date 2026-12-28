using System.Diagnostics.CodeAnalysis;
using System.Linq;

namespace SkySaga.Game.Managers.Entities;

public static class ResourcePickups
{
    private const int GroundSearchDepth = 16;
    private const float RestHeight = 0.25f;
    private const float Scatter = 0.3f;
    private const float PopSpeed = 4f;
    private const float FallSpeed = 3f;
    private const float CreatureDropHeight = 0.75f;
    private const float ChestDropHeight = 1.25f;
    private const int MaxChestPickupsPerItem = 10;

    public static void SpawnFromVoxel(PlayerConnection connection, Vector3Int voxel, byte voxelType, bool collect = true)
    {
        if (connection.WorldManager.TakeOreVein(voxel) is { } vein)
        {
            connection.WorldManager.EntityManager.RemoveEntity(vein.Id);
            connection.PlayerConnectionManager.BroadcastToAll(new EntityRemoved { Id = vein.Id });

            if (collect)
                SpawnOreVeinLoot(connection, vein, voxel);

            return;
        }

        if (voxelType == TreeGrowth.TreeVoxel)
        {
            var cut = connection.WorldManager.CutTreeBlock(voxel);

            if (collect)
                SpawnTreeLoot(connection, cut, voxel);

            return;
        }

        if (!collect || voxelType == WorldChunk.Air || BlockCrcMapping.GetItemCrc(voxelType) is not uint itemCrc)
            return;

        Spawn(connection, itemCrc, 1, new Vector3(voxel.X + 0.5f, voxel.Y + 0.5f, voxel.Z + 0.5f), voxel, connection.PlayerEntity.Id,
            BlockCrcMapping.GetMaterial(voxelType) is { } colour ? [colour] : null);
    }

    public static void SpawnFromVolume(PlayerConnection connection, IReadOnlyCollection<(Vector3Int Cell, byte Type)> blocks)
    {
        List<(Vector3Int Cell, uint Item, uint? Material)> plain = [];

        foreach (var (cell, type) in blocks)
        {
            if (type == TreeGrowth.TreeVoxel || connection.WorldManager.HasOreVein(cell))
                SpawnFromVoxel(connection, cell, type);
            else if (BlockCrcMapping.GetItemCrc(type) is uint item)
                plain.Add((cell, item, BlockCrcMapping.GetMaterial(type)));
        }

        foreach (var stack in plain.GroupBy(block => (block.Item, block.Material)))
            foreach (var part in stack.Chunk(Math.Max(1, StackLimitTable.Get(stack.Key.Item))))
                Spawn(connection, stack.Key.Item, part.Length, new Vector3(part[0].Cell.X + 0.5f, part[0].Cell.Y + 0.5f, part[0].Cell.Z + 0.5f), part[0].Cell,
                    connection.PlayerEntity.Id, stack.Key.Material is { } colour ? [colour] : null);
    }

    public static void ClearVoxel(IWorldManager world, PlayerConnectionManager connections, Vector3Int voxel, byte voxelType)
    {
        if (world.TakeOreVein(voxel) is { } vein)
        {
            world.EntityManager.RemoveEntity(vein.Id);
            connections.BroadcastToAll(new EntityRemoved { Id = vein.Id });
            return;
        }

        if (voxelType == TreeGrowth.TreeVoxel)
            world.CutTreeBlock(voxel);
    }

    public static void SpawnAt(PlayerConnection connection, uint itemCrc, int count, Vector3 position, uint?[]? materials = null)
        => Spawn(connection, itemCrc, count, position, new Vector3Int((int)MathF.Floor(position.X), (int)MathF.Floor(position.Y) + 1, (int)MathF.Floor(position.Z)), connection.PlayerEntity.Id, materials);

    public static void SpawnPlaced(PlayerConnection connection, uint itemCrc, Vector3 position, string? material)
        => Spawn(connection, itemCrc, 1, position, new Vector3Int((int)MathF.Floor(position.X), (int)MathF.Floor(position.Y) + 1, (int)MathF.Floor(position.Z)), owner: 0,
            material is null ? null : [Util.ComputeCrc32(material)], placed: true);

    public static bool RemoveDevice(PlayerConnection connection, Entity device, bool placedOnly)
    {
        if (connection.WorldManager.RemoveDevice(device, placedOnly, out var placed) is not { Count: > 0 } removed)
            return false;

        if (device.TryGetComponent<ClientHealthComponent>(out var health) && health.IsDead)
        {
            connection.PlayerConnectionManager.BroadcastToAll(new EntitySync
            {
                Id = device.Id,
                SyncData = device.GetSyncData(newEntity: false, forOthers: true)
            });
            connection.PlayerConnectionManager.BroadcastToAll(new KillOccurred
            {
                SourceEntityId = health.LastKilledById,
                TargetEntityId = device.Id,
                Kind = health.LastKilledByDamageReason
            });
        }

        foreach (var id in removed)
            connection.PlayerConnectionManager.BroadcastToAll(new EntityRemoved { Id = id });

        if (placed is not null)
            SpawnDeviceDrops(connection, placed);

        return true;
    }

    private static void SpawnDeviceDrops(PlayerConnection connection, WorldManager.PlacedDevice device)
    {
        var voxel = new Vector3Int(device.X, device.Y, device.Z);
        var start = new Vector3(device.X + 0.5f, device.Y + 0.5f, device.Z + 0.5f);
        var owner = connection.PlayerEntity.Id;

        if (device.Owner is null && DeviceTable.TryGetLoot(device.ItemCrc, out var tables))
        {
            foreach (var drop in tables.SelectMany(table => LootTable.Roll(table, "")))
            {
                var materials = drop.Materials.Select((material, index) => material == LootTable.EntityMaterial
                    ? index < device.Materials.Length ? device.Materials[index] : null
                    : material is null ? null : (uint?)Util.ComputeCrc32(material)).ToArray();

                Spawn(connection, drop.ItemCrc, drop.Count, start, voxel, owner, materials, teachItem: drop.TeachItem, perks: drop.Perks);
            }
        }
        else
            Spawn(connection, device.ItemCrc, 1, start, voxel, owner, device.Materials, islandId: device.ReferenceId);

        foreach (var stored in device.Items)
            if (stored is not null)
                Spawn(connection, stored.ItemCrc, stored.Count, start, voxel, owner, stored.Materials, stored.Durability, stored.TeachItem, stored.IslandId, stored.Perks);
    }

    public static void SpawnDropped(PlayerConnection connection, uint itemCrc, int count, uint?[] materials, uint? durability = null, uint? teachItem = null, Guid? islandId = null, uint[]? perks = null)
    {
        if (!connection.PlayerEntity.TryGetComponent<SmoothedTransformComponent>(out var transform))
            return;

        var position = transform.Position;
        var voxel = new Vector3Int((int)MathF.Floor(position.X), (int)MathF.Floor(position.Y) + 1, (int)MathF.Floor(position.Z));

        Spawn(connection, itemCrc, count, position + new Vector3(0, CreatureDropHeight, 0), voxel, owner: 0, materials, durability, teachItem, islandId, perks);
    }

    private static void SpawnTreeLoot(PlayerConnection connection, IReadOnlyList<TreeDrop> cut, Vector3Int voxel)
    {
        var biome = MapSettings.LootPlaceOf(connection.WorldManager);
        var position = new Vector3(voxel.X + 0.5f, voxel.Y + 0.5f, voxel.Z + 0.5f);

        var stacks = cut
            .SelectMany(part => LootTable.Roll(part.LootTable, biome).Select(drop => (drop.ItemCrc, drop.Count,
                Material: drop.Materials.FirstOrDefault() switch
                {
                    LootTable.EntityMaterial => part.Material,
                    null => null,
                    var name => Util.ComputeCrc32(name)
                })))
            .GroupBy(drop => (drop.ItemCrc, drop.Material));

        foreach (var stack in stacks)
        {
            var limit = Math.Max(1, StackLimitTable.Get(stack.Key.ItemCrc));

            for (var left = stack.Sum(drop => drop.Count); left > 0; left -= limit)
                Spawn(connection, stack.Key.ItemCrc, Math.Min(left, limit), position, voxel, connection.PlayerEntity.Id,
                    stack.Key.Material is { } material ? [material] : null);
        }
    }

    private static void SpawnOreVeinLoot(PlayerConnection connection, Entity vein, Vector3Int voxel)
    {
        var material = vein.TryGetComponent<MaterialCompositionComponent>(out var composition) && composition.MaterialList.Length > 0
            ? composition.MaterialList[0]
            : null;
        var position = new Vector3(voxel.X + 0.5f, voxel.Y + 0.5f, voxel.Z + 0.5f);

        foreach (var drop in LootTable.Roll(VeinTable(vein), ""))
        {
            var materials = drop.Materials.Select(name => name == LootTable.EntityMaterial
                ? material
                : name is null ? null : Util.ComputeCrc32(name)).ToArray();

            Spawn(connection, drop.ItemCrc, drop.Count, position, voxel, connection.PlayerEntity.Id, materials);
        }
    }

    public static string VeinTable(Entity vein) => vein.Name == "SparseTreeKeystoneOre" ? "OreSeam_Keystone_LootTable" : "OreSeam_Metal_LootTable";

    public static IEnumerable<(uint Item, uint? Material, float Amount)> CreatureSupply(string creature)
        => LootTableName(creature) is not { } table ? []
            : LootTable.Expected(table, creature.Split('_')[0]).Select(entry => (entry.Drop.ItemCrc, ResolveMaterials(entry.Drop, creature).FirstOrDefault(), entry.Amount));

    public static void SpawnCreatureLoot(PlayerConnection connection, Entity creature)
    {
        if (LootTableName(creature.Name) is not { } tableName
            || !creature.TryGetComponent<SmoothedTransformComponent>(out var transform))
            return;

        DropLoot(connection, creature, transform, tableName);
    }

    public static void SpawnHitLoot(PlayerConnection connection, Entity creature)
    {
        if (creature.Name.Split('_').Select(LootTable.HitLootOf).FirstOrDefault(loot => loot is not null) is not var (tableName, total)
            || !creature.TryGetComponent<SmoothedTransformComponent>(out var transform))
            return;

        var dropped = HitLootDropped.GetOrCreateValue(creature);

        if (dropped.Value >= total)
            return;

        dropped.Value++;
        DropLoot(connection, creature, transform, tableName);
    }

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Entity, System.Runtime.CompilerServices.StrongBox<int>> HitLootDropped = [];

    private static void DropLoot(PlayerConnection connection, Entity creature, SmoothedTransformComponent transform, string tableName)
    {
        var drops = Stacked(LootTable.Roll(tableName, MapSettings.LootPlaceOf(connection.WorldManager, creature.Name.Split('_')[0])));
        var position = transform.Position;
        var voxel = new Vector3Int((int)MathF.Floor(position.X), (int)MathF.Floor(position.Y) + 1, (int)MathF.Floor(position.Z));

        Console.WriteLine($"[Loot] {creature.Name}#{creature.Id} rolled {tableName}: {(drops.Count == 0 ? "nothing" : string.Join(", ", drops.Select(drop => $"{drop.Count} x {ItemTable.NameOf(ItemTable.IndexOf(drop.ItemCrc))}")))}");

        foreach (var drop in drops)
            Spawn(connection, drop.ItemCrc, drop.Count, position + new Vector3(0, CreatureDropHeight, 0), voxel, owner: 0,
                ResolveMaterials(drop, creature.Name), teachItem: drop.TeachItem, perks: drop.Perks);
    }

    public static void SpawnChestLoot(PlayerConnection connection, Entity chest, Vector3 position, string? tableName, IReadOnlyList<(uint ItemCrc, int Count, uint?[] Materials)> questItems)
    {
        var start = position + new Vector3(0, ChestDropHeight, 0);
        var voxel = new Vector3Int((int)MathF.Floor(start.X), (int)MathF.Floor(start.Y) + 1, (int)MathF.Floor(start.Z));
        var stacks = (tableName is null ? [] : LootTable.Roll(tableName, MapSettings.LootPlaceOf(connection.WorldManager)))
            .Select(drop => (drop.ItemCrc, drop.Count, Materials: ResolveMaterials(drop, ""), drop.TeachItem, drop.Perks))
            .GroupBy(drop => (drop.ItemCrc, drop.TeachItem, Materials: string.Join(',', drop.Materials), Perks: string.Join(',', drop.Perks ?? [])))
            .SelectMany(group => group.Chunk((group.Count() + MaxChestPickupsPerItem - 1) / MaxChestPickupsPerItem)
                .Select(rolls => (group.Key.ItemCrc, Count: rolls.Sum(drop => drop.Count), group.First().Materials, group.Key.TeachItem, group.First().Perks)))
            .Concat(questItems.Select(item => (item.ItemCrc, item.Count, item.Materials, TeachItem: (uint?)null, Perks: (uint[]?)null)))
            .ToList();

        Console.WriteLine($"[Chest] {chest.Name}#{chest.Id} opened by player {connection.PlayerEntity.Id}, {tableName ?? "quest items only"}: "
            + string.Join(", ", stacks.Select(stack => $"{stack.Count} x {ItemTable.NameOf(ItemTable.IndexOf(stack.ItemCrc))}")));

        foreach (var stack in stacks)
        {
            var limit = Math.Max(1, StackLimitTable.Get(stack.ItemCrc));

            for (var left = stack.Count; left > 0; left -= limit)
                Spawn(connection, stack.ItemCrc, Math.Min(left, limit), start, voxel, connection.PlayerEntity.Id,
                    stack.Materials.Any(material => material is not null) ? stack.Materials : null, teachItem: stack.TeachItem, perks: stack.Perks);
        }
    }

    private static readonly Dictionary<string, string> SpeciesMeats = new(StringComparer.OrdinalIgnoreCase)
    {
        ["Sheep"] = "Lamb_Meat",
        ["Boar"] = "Pig_Meat",
        ["Skitterling"] = "Beetle_Meat",
        ["Scarab"] = "Beetle_Meat",
        ["FennecFox"] = "Fox_Meat",
        ["Penguin"] = "Chicken_Meat",
    };

    private static uint?[] ResolveMaterials(LootDrop drop, string entityName)
    {
        var defaults = MaterialTable.TryGet(drop.ItemCrc, out var materials) ? materials : [];
        var result = new uint?[drop.Materials.Length];

        for (var i = 0; i < drop.Materials.Length; i++)
        {
            result[i] = drop.Materials[i] switch
            {
                null => null,
                LootTable.EntityMaterial => i < defaults.Length && defaults[i] is { } material && LootTable.IsMeat(material) && MeatMaterialOf(entityName) is { } meat
                    ? Util.ComputeCrc32(meat)
                    : null,
                var specific => Util.ComputeCrc32(specific),
            };
        }

        return result;
    }

    private static string? MeatMaterialOf(string entityName)
    {
        var tokens = entityName.Split('_');

        foreach (var token in tokens)
        {
            if (SpeciesMeats.TryGetValue(token, out var meat))
                return meat;
        }

        for (var length = tokens.Length; length > 0; length--)
        {
            for (var start = 0; start + length <= tokens.Length; start++)
            {
                var candidate = string.Join('_', tokens[start..(start + length)]) + "_Meat";

                if (LootTable.IsMeat(candidate))
                    return candidate;
            }
        }

        return null;
    }

    private static string? LootTableName(string entityName)
        => entityName.Split('_')
            .SelectMany(token => new[] { $"Base_{token}_LootTable", $"NPC_{token}_LootTable" })
            .FirstOrDefault(LootTable.Exists);

    private static List<LootDrop> Stacked(List<LootDrop> drops)
        => [.. drops.GroupBy(drop => (drop.ItemCrc, drop.TeachItem, Materials: string.Join(',', drop.Materials), Perks: string.Join(',', drop.Perks ?? [])))
            .SelectMany(group => group.Chunk((group.Count() + MaxChestPickupsPerItem - 1) / MaxChestPickupsPerItem)
                .Select(rolls => rolls[0] with { Count = rolls.Sum(drop => drop.Count) }))];

    private static void Spawn(PlayerConnection connection, uint itemCrc, int count, Vector3 start, Vector3Int groundFrom, int owner, uint?[]? materials = null, uint? durability = null, uint? teachItem = null, Guid? islandId = null, uint[]? perks = null, bool placed = false)
    {
        if (ItemTable.IndexOf(itemCrc) == 0)
            return;

        var entityManager = connection.WorldManager.EntityManager;

        if (connection.PlayerInitializer.CreateInventoryItem(itemCrc, count, materialOverrides: materials, durability: durability, teachItem: teachItem, islandId: islandId, perks: perks) is not { } item)
            return;

        if (!entityManager.TryCreateEntity("Pickup", out var pickup)
            || !pickup.TryGetComponent<ClientResourcePickupComponent>(out var component))
        {
            entityManager.RemoveEntity(item.Id);
            return;
        }

        var target = new Vector3(
            start.X + (placed ? 0f : RandomOffset()),
            GroundBelow(connection, groundFrom) + RestHeight,
            start.Z + (placed ? 0f : RandomOffset()));

        component.InventoryItemEntity = item.Id;
        component.OwningEntity = owner != 0 && !HasRoom(connection, item, itemCrc) ? 0 : owner;
        component.StartPosition = start;
        component.StartVelocity = new Vector3(RandomOffset(), PopSpeed, RandomOffset());
        component.TargetPosition = target;
        component.TargetVelocity = new Vector3(0, -FallSpeed, 0);

        if (pickup.TryGetComponent<TransformComponent>(out var transform))
            transform.Position = target;

        Broadcast(connection, item);
        Broadcast(connection, pickup);

        Console.WriteLine($"[Pickup] {pickup.Id} {count} x {ItemTable.NameOf(ItemTable.IndexOf(itemCrc))} item {item.Id} at {start} owner {owner}");
    }

    public static void Assign(PlayerConnection connection, int pickupId)
    {
        if (!TryGetPickup(connection, pickupId, out var pickup, out var component) || connection.WorldManager.Match?.PickupAssigned(connection, pickup) == true)
            return;

        if (component.OwningEntity == 0)
            component.OwningEntity = connection.PlayerEntity.Id;

        Console.WriteLine($"[Pickup] {pickupId} assigned to {component.OwningEntity} (requested by {connection.PlayerEntity.Id})");
    }

    public static void Finalize(PlayerConnection connection, int pickupId)
    {
        if (!TryGetPickup(connection, pickupId, out var pickup, out var component) || connection.WorldManager.Match?.PickupCollected(connection, pickup) == true)
            return;

        if (component.OwningEntity != connection.PlayerEntity.Id)
        {
            Console.WriteLine($"[Pickup] {pickupId} finalize by {connection.PlayerEntity.Id} rejected, owner {component.OwningEntity}");
            return;
        }

        var entityManager = connection.WorldManager.EntityManager;

        if (!entityManager.TryGetEntity(component.InventoryItemEntity, out var item)
            || !item.TryGetComponent<InventoryItemComponent>(out var itemComponent)
            || !connection.PlayerEntity.TryGetComponent<ClientInventoryComponent>(out var inventory))
        {
            RemoveAfterSync(connection, pickup.Id);
            return;
        }

        var slotData = itemComponent.InventorySlotData;
        var collected = false;

        if (slotData.Name is uint currency && InventoryItems.CollectCurrency(connection, currency, slotData.Count))
        {
            RemoveAfterSync(connection, item.Id);
            collected = true;
            Console.WriteLine($"[Pickup] {pickupId} added to the wallet");
        }
        else if (FillStacks(entityManager, inventory, item, slotData.Count) is var stacked && stacked == slotData.Count)
        {
            RemoveAfterSync(connection, item.Id);
            collected = true;
            Console.WriteLine($"[Pickup] {pickupId} stacked");
        }
        else
        {
            var free = inventory.InventoryEntityList.IndexOf(0, (int)ClientEquippedItemComponent.SlotCount);

            if (stacked > 0)
                itemComponent.InventorySlotData = slotData.WithCount(slotData.Count - stacked);

            if (free < 0)
            {
                component.OwningEntity = 0;
                Console.WriteLine($"[Pickup] {pickupId} not collected, inventory full, {stacked} stacked");
                CountCollected(connection, item, stacked);
                return;
            }

            var list = inventory.InventoryEntityList.ToList();
            list[free] = item.Id;
            inventory.InventoryEntityList = list;
            collected = true;
            Console.WriteLine($"[Pickup] {pickupId} placed in slot {free}");
        }

        RemoveAfterSync(connection, pickup.Id);

        if (collected)
            CountCollected(connection, item, slotData.Count);
    }

    private static void CountCollected(PlayerConnection connection, Entity item, int count)
    {
        if (count <= 0 || connection.WorldManager.Info.HasTemporaryInventory
            || !item.TryGetComponent<InventoryItemComponent>(out var component) || component.InventorySlotData.Name is not uint itemCrc)
            return;

        JobChallengeProgress.Harvested(connection, itemCrc, count);
        JobExperience.Harvested(connection, itemCrc, count, new InventoryItemRef { Kind = ItemTable.IndexOf(itemCrc), Amounts = [.. MaterialsOf(item)] });
    }

    internal static uint?[] MaterialsOf(Entity item)
        => item.TryGetComponent<MaterialCompositionComponent>(out var composition) ? composition.MaterialList : [];

    private static bool HasRoom(PlayerConnection connection, Entity item, uint itemCrc)
    {
        if (!connection.PlayerEntity.TryGetComponent<ClientInventoryComponent>(out var inventory))
            return false;

        return inventory.InventoryEntityList.IndexOf(0, (int)ClientEquippedItemComponent.SlotCount) >= 0
            || InventoryItems.IsWalletCurrency(connection, itemCrc)
            || StacksFor(connection.WorldManager.EntityManager, inventory, item).Count > 0;
    }

    internal static int FillStacks(IMapEntityManager entityManager, ClientInventoryComponent inventory, Entity item, int count)
    {
        var left = count;

        foreach (var stack in StacksFor(entityManager, inventory, item))
        {
            if (left <= 0)
                break;

            var part = Math.Min(left, RoomIn(stack));
            stack.InventorySlotData = stack.InventorySlotData.WithCount(stack.InventorySlotData.Count + part);
            left -= part;
        }

        return count - left;
    }

    internal static int RoomIn(InventoryItemComponent stack)
        => stack.InventorySlotData.IsUnlimited ? int.MaxValue : Math.Max(0, StackLimitTable.Get(stack.InventorySlotData.Name) - stack.InventorySlotData.Count);

    internal static List<InventoryItemComponent> StacksFor(IMapEntityManager entityManager, ClientInventoryComponent inventory, Entity item)
    {
        if (!item.TryGetComponent<InventoryItemComponent>(out var component))
            return [];

        List<InventoryItemComponent> stacks = [];

        foreach (var entityId in inventory.InventoryEntityList)
            if (entityId != 0
                && entityId != item.Id
                && entityManager.TryGetEntity(entityId, out var entity)
                && entity.TryGetComponent<InventoryItemComponent>(out var candidate)
                && candidate.InventorySlotData.Name == component.InventorySlotData.Name
                && (candidate.InventorySlotData.IsUnlimited || !component.InventorySlotData.IsUnlimited)
                && candidate.TeachItemCrc == component.TeachItemCrc
                && IslandPromoters.IslandOf(entity) == IslandPromoters.IslandOf(item)
                && MaterialsOf(entity).SequenceEqual(MaterialsOf(item))
                && RoomIn(candidate) > 0)
                stacks.Add(candidate);

        return stacks;
    }

    private static bool TryGetPickup(PlayerConnection connection, int pickupId, [NotNullWhen(true)] out Entity? pickup, [NotNullWhen(true)] out ClientResourcePickupComponent? component)
    {
        component = null;

        if (connection.WorldManager.EntityManager.TryGetEntity(pickupId, out pickup)
            && pickup.TryGetComponent(out component))
            return true;

        Console.WriteLine($"[Pickup] unknown pickup {pickupId}");
        return false;
    }

    private static float GroundBelow(PlayerConnection connection, Vector3Int voxel)
    {
        for (var y = voxel.Y - 1; y >= Math.Max(0, voxel.Y - GroundSearchDepth); y--)
        {
            if (RunActionListReceived.GetWorldVoxel(connection, new Vector3Int(voxel.X, y, voxel.Z)) != WorldChunk.Air)
                return y + 1;
        }

        return voxel.Y;
    }

    private static float RandomOffset() => (Random.Shared.NextSingle() * 2 - 1) * Scatter;

    private static void Remove(PlayerConnection connection, int entityId)
    {
        connection.WorldManager.EntityManager.RemoveEntity(entityId);
        connection.PlayerConnectionManager.BroadcastToAll(new EntityRemoved { Id = entityId });
    }

    private static void RemoveAfterSync(PlayerConnection connection, int entityId)
    {
        connection.WorldManager.EntityManager.RemoveEntity(entityId);
        connection.PlayerConnectionManager.BroadcastRemovedAfterSync(entityId);
    }

    private static void Broadcast(PlayerConnection connection, Entity entity)
        => connection.PlayerConnectionManager.BroadcastToAll(new EntityAdd
        {
            Id = entity.Id,
            NameHash = Util.ComputeCrc32(entity.Name),
            SyncData = entity.GetSyncData(newEntity: true)
        });
}
