using System.Linq;

namespace SkySaga.Game.Managers.World;

public sealed class CrumbleBlocks(IWorldManager world, PlayerConnectionManager connections)
{
    private const string Block = "CrumbleVoxel";
    private const byte EntityVoxel = 39;
    private const float FootTolerance = 0.1f;
    private const float BodyHalfWidth = 0.4f;

    private static readonly TimeSpan CrumbleDelay = TimeSpan.FromSeconds(0.3);
    private static readonly TimeSpan Recovery = TimeSpan.FromSeconds(1.5);
    private static readonly uint ShakeAction = Util.ComputeCrc32("Action_CrumbleVoxelDamaged");

    private readonly Dictionary<int, DateTime> _crumblesAt = [];
    private readonly HashSet<int> _gone = [];

    private bool CanCrumble => world.Info.IsCopy || !world.Info.HasSavedState;

    public void Touch(Entity player, IEnumerable<uint> touched, DateTime now)
    {
        if (!CanCrumble || Combat.PositionOf(player) is not { } feet)
            return;

        var cells = touched.Select(world.CellOfTouchId)
            .Where(cell => feet.Y >= cell.Y + 1 - FootTolerance && world.ChunkManager.GetVoxel(cell) == EntityVoxel).ToHashSet();

        if (cells.Count == 0)
            return;

        foreach (var block in world.EntityManager.Entities.Where(entity => entity.Name == Block && !_crumblesAt.ContainsKey(entity.Id)).ToList())
            if (CellOf(block) is { } cell && cells.Contains(cell) && _crumblesAt.TryAdd(block.Id, now + CrumbleDelay))
                connections.BroadcastToAll(new RunMeandrosActions { ActionListId = ShakeAction, EntityId = block.Id });
    }

    public bool Destroyed(Entity block)
    {
        if (block.Name != Block || !CanCrumble || !world.IsProtectedDevice(block))
            return false;

        Crumble(block);
        return true;
    }

    public void Tick(DateTime now)
    {
        foreach (var (id, at) in _crumblesAt.Where(entry => entry.Value <= now).ToList())
        {
            _crumblesAt.Remove(id);

            if (world.EntityManager.TryGetEntity(id, out var block) && block.TryGetComponent<ClientHealthComponent>(out var health) && !health.IsDead)
            {
                health.Damage(health.MaxHP, HealthComponent.DamageReasonSelfDestruct, id);
                Crumble(block);
            }
        }

        foreach (var id in _gone.ToList())
        {
            if (!world.EntityManager.TryGetEntity(id, out var block) || !block.TryGetComponent<ClientHealthComponent>(out var health) || CellOf(block) is not { } cell)
            {
                _gone.Remove(id);
                continue;
            }

            if (now - health.DiedUtc < Recovery || IsOccupied(cell))
                continue;

            _gone.Remove(id);
            health.Revive();

            if (world.ChunkManager.GetVoxel(cell) == WorldChunk.Air)
                world.ChunkManager.SetVoxelUnsaved(cell, EntityVoxel);
        }
    }

    private void Crumble(Entity block)
    {
        _crumblesAt.Remove(block.Id);
        _gone.Add(block.Id);

        if (CellOf(block) is { } cell && world.ChunkManager.GetVoxel(cell) == EntityVoxel)
            world.ChunkManager.SetVoxelUnsaved(cell, WorldChunk.Air);

        Console.WriteLine($"[Crumble] {block.Name}#{block.Id} crumbles");
    }

    private static Vector3Int? CellOf(Entity block)
        => block.TryGetComponent<TransformComponent>(out var transform)
            ? ClientVoxelLinkComponent.WorldCell(transform.Position, transform.YawDegrees, new Vector3Int(0, 0, 0)) : null;

    private bool IsOccupied(Vector3Int cell)
        => connections.GetAllConnections().Where(connection => connection.IsPlayerInitialized).Select(connection => connection.PlayerEntity)
            .Concat(world.EntityManager.Entities.Where(entity => entity.TryGetComponent<ClientEnemyAiComponent>(out _)))
            .Any(body => Combat.PositionOf(body) is { } at
                && at.X + BodyHalfWidth > cell.X && at.X - BodyHalfWidth < cell.X + 1
                && at.Z + BodyHalfWidth > cell.Z && at.Z - BodyHalfWidth < cell.Z + 1
                && at.Y + Combat.BodyHeight > cell.Y && at.Y < cell.Y + 1);
}
