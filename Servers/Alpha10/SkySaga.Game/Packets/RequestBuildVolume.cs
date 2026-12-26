using System.Linq;
using System.Numerics;
using SkySaga.Game.Database;

namespace SkySaga.Game.Packets;

public static class RequestBuildVolume
{
    private const string Gauntlet = "Tool_Settler_Generic_VolumeBuild";
    private const int MaxSize = 16;
    private const int MaxReach = 32;
    private const int AxisMax = 3;

    private enum Stage
    {
        PlaneDrag,
        PlaneLock,
        ExtrudeDrag,
        Place,
        Dig,
        Cancel,
    }

    private readonly record struct Box(Vector3Int Min, Vector3Int Max)
    {
        public int[] Size => [Max.X - Min.X + 1, Max.Y - Min.Y + 1, Max.Z - Min.Z + 1];

        public IEnumerable<Vector3Int> Cells()
        {
            for (var y = Min.Y; y <= Max.Y; y++)
                for (var z = Min.Z; z <= Max.Z; z++)
                    for (var x = Min.X; x <= Max.X; x++)
                        yield return new Vector3Int(x, y, z);
        }
    }

    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        if (!bitStream.ReadFullWidthUInt32(out var first)) return false;
        if (!bitStream.ReadFullWidthUInt32(out var last)) return false;
        if (!bitStream.ReadInt32(byte.MaxValue, out _)) return false;
        if (!bitStream.ReadInt32(AxisMax, out var axis)) return false;
        if (!bitStream.ReadInt32((int)Stage.Cancel + 1, out var stage)) return false;

        if ((Stage)stage >= Stage.Cancel || axis >= AxisMax)
            return true;

        var definition = connection.WorldManager.Definition;

        if (!UpdateVoxelDamage.TryUnpackVoxelId(definition, first, out var min)
            || !UpdateVoxelDamage.TryUnpackVoxelId(definition, last, out var max)
            || new Box(min, max) is var box && box.Size.Any(length => length is < 1 or > MaxSize)
            || !IsInReach(connection, box)
            || OtherHand(connection) is not { } hand)
        {
            Console.WriteLine($"[BuildVolume] {connection.CharacterName} {(Stage)stage} rejected");
            return true;
        }

        switch ((Stage)stage)
        {
            case Stage.PlaneDrag:
            case Stage.PlaneLock:
                JobChallengeProgress.UsedGauntlet(connection, ((Stage)stage).ToString(), box.Size.Where((_, side) => side != axis).Min());
                return true;
            case Stage.ExtrudeDrag:
                JobChallengeProgress.UsedGauntlet(connection, nameof(Stage.ExtrudeDrag), box.Size[axis]);
                return true;
        }

        if (connection.CharacterId is not { } builder || !WorldStore.CanBuild(connection.WorldManager.Info, builder))
        {
            Console.WriteLine($"[BuildVolume] {connection.CharacterName} may not build in {connection.WorldManager.Info.Kind} {connection.WorldManager.Info.Id}; ignored");
            return true;
        }

        JobChallengeProgress.UsedGauntlet(connection, "ExtrudeLock", 0);

        var changed = (Stage)stage == Stage.Place ? Place(connection, box, hand) : Dig(connection, box, hand);

        if (changed > 0)
            JobChallengeProgress.UsedGauntlet(connection, (Stage)stage == Stage.Place ? "PlaceVolume" : "DigVolume", changed);

        Console.WriteLine($"[BuildVolume] {connection.CharacterName} {(Stage)stage} {box.Min}..{box.Max}: {changed} blocks");
        return true;
    }

    private static int Place(PlayerConnection connection, Box box, Entity held)
    {
        if (!held.TryGetComponent<InventoryItemComponent>(out var heldItem)
            || heldItem.InventorySlotData.Name is not uint itemCrc
            || BlockCrcMapping.GetBlockId(itemCrc, ResourcePickups.MaterialsOf(held)) is not int block)
            return 0;

        var world = connection.WorldManager;
        var taken = world.DeviceCells();
        var cells = box.Cells()
            .Where(cell => world.ChunkManager.GetVoxel(cell) == WorldChunk.Air
                && !taken.Contains(cell)
                && !world.IsDoorCell(cell)
                && world.MayEdit(connection.PlayerEntity.Id, cell))
            .ToList();

        var materials = ResourcePickups.MaterialsOf(held);

        if (cells.Count == 0 || !Consume(connection, held, heldItem, itemCrc, cells.Count))
            return 0;

        world.ChunkManager.SetVoxels([.. cells.Select(cell => (cell, (byte)block))]);

        foreach (var cell in cells)
        {
            world.VoxelDamage.TryRemove(cell, out _);
            world.VoxelRegeneration.TryRemove(cell, out _);
            JobChallengeProgress.PlacedItem(connection, itemCrc, materials);
        }

        connection.Ai.Hear(connection.PlayerEntity, "Build");
        return cells.Count;
    }

    private static int Dig(PlayerConnection connection, Box box, Entity tool)
    {
        if (!tool.TryGetComponent<InventoryItemComponent>(out var item)
            || item.InventorySlotData.Name is not uint toolCrc
            || !ToolStatTable.TryGet(toolCrc, out var stats)
            || ItemWear.IsBroken(tool))
            return 0;

        var world = connection.WorldManager;
        var blocks = new List<(Vector3Int Cell, byte Type)>();
        var hits = 0;

        foreach (var cell in box.Cells())
        {
            var type = world.ChunkManager.GetVoxel(cell);

            if (type == WorldChunk.Air
                || !VoxelTable.TryGet(type, out var voxel)
                || !voxel.IsDiggable
                || voxel.MiningToughnessTier > stats.MiningPowerTier
                || !world.MayEdit(connection.PlayerEntity.Id, cell))
                continue;

            hits += (int)MathF.Ceiling(voxel.Durability / RunActionListReceived.DigDamage(stats.DigLevel - voxel.Resistance));
            blocks.Add((cell, type));
        }

        if (blocks.Count == 0 || !ItemWear.CanTake(tool, hits))
            return 0;

        ItemWear.ToolHit(tool, hits);
        world.ChunkManager.SetVoxels([.. blocks.Select(block => (block.Cell, WorldChunk.Air))]);

        foreach (var (cell, _) in blocks)
        {
            world.VoxelRegeneration.TryRemove(cell, out _);

            if (world.VoxelDamage.TryRemove(cell, out _) && UpdateVoxelDamage.TryPackVoxelId(world.Definition, cell, out var voxelId))
                connection.PlayerConnectionManager.BroadcastToAll(new RemoveVoxelDamage { VoxelId = voxelId });
        }

        ResourcePickups.SpawnFromVolume(connection, blocks);
        connection.Ai.Hear(connection.PlayerEntity, "Dig");
        return blocks.Count;
    }

    private static bool Consume(PlayerConnection connection, Entity held, InventoryItemComponent heldItem, uint itemCrc, int count)
    {
        if (heldItem.InventorySlotData.IsUnlimited)
            return true;

        if (!connection.PlayerEntity.TryGetComponent<ClientInventoryComponent>(out var inventory))
            return false;

        var materials = ResourcePickups.MaterialsOf(held);
        List<(int Slot, int Count)> takes = [];
        var left = count;

        var stacks = inventory.InventoryEntityList
            .Select((entityId, slot) => (entityId, slot))
            .Where(entry => entry.entityId != 0)
            .OrderBy(entry => entry.entityId == held.Id);

        foreach (var (entityId, slot) in stacks)
        {
            if (left == 0)
                break;

            if (!connection.WorldManager.EntityManager.TryGetEntity(entityId, out var entity)
                || !entity.TryGetComponent<InventoryItemComponent>(out var stack)
                || stack.InventorySlotData.Name != itemCrc
                || !ResourcePickups.MaterialsOf(entity).SequenceEqual(materials))
                continue;

            var used = Math.Min(left, stack.InventorySlotData.Count);
            takes.Add((slot, used));
            left -= used;
        }

        if (left > 0)
            return false;

        foreach (var (slot, used) in takes)
            InventoryItems.Take(connection, connection.PlayerEntity.Id, slot, used);

        return true;
    }

    private static Entity? OtherHand(PlayerConnection connection)
    {
        if (!connection.PlayerEntity.TryGetComponent<ClientEquippedItemComponent>(out var equipped)
            || !connection.PlayerEntity.TryGetComponent<ClientInventoryComponent>(out var inventory))
            return null;

        const int left = (int)ClientEquippedItemComponent.Slot.LeftHand;
        const int right = (int)ClientEquippedItemComponent.Slot.RightHand;
        var gauntlet = ItemTable.IndexOf(Gauntlet);

        var other = equipped.EquippedItems[left] == gauntlet ? right
            : equipped.EquippedItems[right] == gauntlet ? left
            : -1;

        if (other < 0 || equipped.EquippedItemUuids[other] is not { } uuid)
            return null;

        return inventory.InventoryEntityList
            .Select(id => id != 0 && connection.WorldManager.EntityManager.TryGetEntity(id, out var item) ? item : null)
            .FirstOrDefault(item => item is not null
                && item.TryGetComponent<InventoryItemComponent>(out var component)
                && Guid.TryParse(component.InventorySlotData.ItemUUID, out var candidate)
                && candidate == uuid);
    }

    private static bool IsInReach(PlayerConnection connection, Box box)
    {
        if (Combat.PositionOf(connection.PlayerEntity) is not Vector3 position)
            return false;

        var nearest = Vector3.Clamp(position, new Vector3(box.Min.X, box.Min.Y, box.Min.Z), new Vector3(box.Max.X + 1, box.Max.Y + 1, box.Max.Z + 1));
        return Vector3.Distance(position, nearest) <= MaxReach;
    }
}
