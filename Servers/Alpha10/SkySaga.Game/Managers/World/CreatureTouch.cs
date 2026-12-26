using System.Linq;

namespace SkySaga.Game.Managers.World;

public sealed class CreatureTouch(IWorldManager world, PlayerConnectionManager connections, AiManager ai)
{
    private const float FootHalfWidth = 0.3f;
    private const float FootDepth = 0.1f;

    private readonly Dictionary<int, DateTime> _cooldowns = [];

    public void Touch(Entity creature, ClientHealthComponent health, Vector3 feet, DateTime now)
    {
        var cells = CellsUnder(feet);

        if (cells.TrueForAll(cell => world.ChunkManager.GetVoxel(cell) is not (TouchTraps.HazardousVoxel or TouchTraps.MagmaVoxel or CrumbleBlocks.EntityVoxel)))
            return;

        ai.Crumbles.Touch(creature, cells, now);

        var ready = !_cooldowns.TryGetValue(creature.Id, out var next) || now >= next;

        if (ai.Traps.Touch(creature, cells, now, ready))
        {
            _cooldowns[creature.Id] = now + TouchTraps.SharedCooldown;
            return;
        }

        if (!ready || health.IsDead || !cells.Exists(cell => world.ChunkManager.GetVoxel(cell) == TouchTraps.MagmaVoxel))
            return;

        _cooldowns[creature.Id] = now + TouchTraps.SharedCooldown;
        health.Damage(TouchTraps.MagmaDamage, HealthComponent.DamageReasonTemperatureHot);

        connections.BroadcastToAll(new HitOccurred
        {
            SourceEntityId = creature.Id,
            TargetEntityId = creature.Id,
            Amount = TouchTraps.MagmaDamage,
            Kind = HealthComponent.DamageReasonTemperatureHot
        });

        if (!health.IsDead)
        {
            ai.Disturb(creature);
            return;
        }

        connections.BroadcastToAll(new KillOccurred
        {
            SourceEntityId = creature.Id,
            TargetEntityId = creature.Id,
            Kind = HealthComponent.DamageReasonTemperatureHot
        });

        Console.WriteLine($"[Touch] {creature.Name}#{creature.Id} burned on magma");
    }

    public void Forget(int creatureId) => _cooldowns.Remove(creatureId);

    private static List<Vector3Int> CellsUnder(Vector3 feet)
    {
        List<Vector3Int> cells = [];

        for (var x = -1; x <= 1; x += 2)
            for (var z = -1; z <= 1; z += 2)
            {
                var cell = new Vector3Int((int)MathF.Floor(feet.X + x * FootHalfWidth), (int)MathF.Floor(feet.Y - FootDepth), (int)MathF.Floor(feet.Z + z * FootHalfWidth));

                if (!cells.Contains(cell))
                    cells.Add(cell);
            }

        return cells;
    }
}
