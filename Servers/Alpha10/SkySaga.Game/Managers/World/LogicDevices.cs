using System.Linq;

namespace SkySaga.Game.Managers.World;

public sealed class LogicDevices(IWorldManager world, PlayerConnectionManager connections, AiManager ai)
{
    private sealed class Cage
    {
        public Entity? Creature;
        public DateTime NextSpawn;
    }

    private sealed class Turret
    {
        public DateTime NextShot;
        public DateTime? LaunchAt;
    }

    public static readonly (float Input, float Output)[] DartDamage = [(-10, 686), (0, 552), (10, 423)];

    private const string TargetPrefix = "LogicNetwork_Input_Target_";
    private const string BarrelPrefix = "LogicNetwork_Exploding_Barrel";
    private const string TurretPrefix = "LogicNetwork_Output_DartTrap";
    private const string FireworkLauncher = "Lumo_Out_FireworkLauncher_Xu";
    private const string FireworkAction = "Launch_Firework";
    private const string DartAction = "Launch_Dart_Trap_Arrow";
    private const string BlastAction = "HeavyAttack_BombExplode";

    private const float TurretRange = 20f;
    private const float TurretAngle = 30f;
    private const float TurretWindUp = 0.1f;
    private const float TurretCycle = 1f;
    private const float AimHeight = 1f;
    private const float DirectionScale = 64f;
    private const float SightStep = 0.25f;

    private const float BlastRange = 2.3f;
    private const float BlastHeight = 0.5f;
    private const float BlastWeaponLevel = 3.5f;
    private const float BlastDigLevel = 20f;
    private const float BlastMiningTier = 6f;
    private const float BlastPitch = 15f;
    private const uint BlastDuration = 1;
    private const float BlastDurationUnits = 8f;

    private const float FireworkCycle = 5f;

    private const int CageMinRadius = 2;
    private const int CageMaxRadius = 6;

    private static readonly TimeSpan HitFuse = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan Reappear = TimeSpan.FromSeconds(5);
    private static readonly uint PerformerKey = Util.ComputeCrc32("Default Performer");
    private static readonly uint BlastEffect = Util.ComputeCrc32("360Explosion_Medium");

    private static readonly CreatureAbility Dart = new(DartAction, Util.ComputeCrc32(DartAction), Util.ComputeCrc32("Action_LaunchProjectile"),
        TurretRange, 0.1f, 0.5f, 0.4f, 0f, 1f, ["ActionProjectile"]);

    private static readonly CreatureAbility Firework = new(FireworkAction, Util.ComputeCrc32(FireworkAction), Util.ComputeCrc32("Action_FireworkLauncher_LaunchFirework"),
        0f, 0f, FireworkCycle, 0f, 0f, 1f, ["ActionProjectile"]);

    private static readonly CreatureAbility Blast = new(BlastAction, Util.ComputeCrc32(BlastAction), 0, BlastRange, 0f, 0f, 0f, 0f, 1f, []);

    private readonly Dictionary<int, Cage> _cages = [];
    private readonly Dictionary<int, Turret> _turrets = [];
    private readonly Dictionary<int, DateTime> _fuses = [];
    private readonly Dictionary<int, DateTime> _nextFireworks = [];

    public static bool IsFireworkLauncher(Entity entity) => entity.Name == FireworkLauncher;

    public bool StrikeTarget(Entity target)
    {
        if (!target.Name.StartsWith(TargetPrefix, StringComparison.Ordinal))
            return false;

        if (target.TryGetComponent<ClientHealthComponent>(out var health))
        {
            if (health.IsDead)
                return true;

            health.Damage(health.MaxHP, HealthComponent.DamageReasonAttack);
        }

        world.Logic.Pulse(target, DateTime.UtcNow);
        return true;
    }

    public bool StrikeBarrel(Entity barrel)
    {
        if (!IsBarrel(barrel))
            return false;

        LightFuse(barrel, DateTime.UtcNow + HitFuse);
        return true;
    }

    public void Tick(DateTime now)
    {
        var devices = world.Logic.Devices.ToList();
        var ids = devices.Select(device => device.Id).ToHashSet();

        foreach (var id in _cages.Keys.Where(id => !ids.Contains(id)).ToList())
        {
            Despawn(_cages[id]);
            _cages.Remove(id);
        }

        foreach (var id in _turrets.Keys.Where(id => !ids.Contains(id)).ToList())
            _turrets.Remove(id);

        foreach (var id in _fuses.Keys.Where(id => !ids.Contains(id)).ToList())
            _fuses.Remove(id);

        foreach (var id in _nextFireworks.Keys.Where(id => !ids.Contains(id)).ToList())
            _nextFireworks.Remove(id);

        foreach (var device in devices)
        {
            if (IsBarrel(device))
                UpdateBarrel(device, now);
            else if (device.Name.StartsWith(TurretPrefix, StringComparison.Ordinal))
                UpdateTurret(device, now);
            else if (IsFireworkLauncher(device))
                UpdateFireworkLauncher(device, now);
            else if (LogicCageTable.TryGet(device.Name, out var creature))
                UpdateCage(device, creature, now);
            else if (device.Name.StartsWith(TargetPrefix, StringComparison.Ordinal))
                Restore(device, now);
        }
    }

    private static bool IsBarrel(Entity entity) => entity.Name.StartsWith(BarrelPrefix, StringComparison.Ordinal);

    private static bool IsDead(Entity entity) => entity.TryGetComponent<ClientHealthComponent>(out var health) && health.IsDead;

    private static void Restore(Entity device, DateTime now)
    {
        if (!device.TryGetComponent<ClientHealthComponent>(out var health) || !health.IsDead || now - health.DiedUtc < Reappear)
            return;

        health.Revive();
        Console.WriteLine($"[Logic] {device.Name}#{device.Id} reappeared");
    }

    private void LightFuse(Entity barrel, DateTime at)
    {
        if (!_fuses.TryGetValue(barrel.Id, out var current) || at < current)
            _fuses[barrel.Id] = at;
    }

    private void UpdateBarrel(Entity barrel, DateTime now)
    {
        Restore(barrel, now);

        if (!barrel.TryGetComponent<ClientHealthComponent>(out var health))
            return;

        if (!_fuses.ContainsKey(barrel.Id))
        {
            if (health.IsDead || !world.Logic.IsSignalled(barrel))
                return;

            LightFuse(barrel, now);
        }

        if (!health.IsDead && now < _fuses[barrel.Id])
            return;

        _fuses.Remove(barrel.Id);

        if (!health.IsDead)
            health.Damage(health.MaxHP);

        Explode(barrel, now);
    }

    private void Explode(Entity barrel, DateTime now)
    {
        if (!barrel.TryGetComponent<TransformComponent>(out var transform))
            return;

        var center = transform.Position + Vector3.UnitY * BlastHeight;

        connections.BroadcastToAll(new AoETriggered { SourceId = BlastEffect, Shape = BlastDuration, Position = center, Direction = Direction(Forward(transform)) });
        Console.WriteLine($"[Logic] {barrel.Name}#{barrel.Id} exploded at {center}");

        foreach (var body in Bodies())
        {
            if (Combat.PositionOf(body) is not Vector3 position || IsDead(body)
                || Vector3.Distance(Combat.NearestBodyPoint(position, center), center) > BlastRange)
                continue;

            Combat.CreatureAttack(ai, connections, world, barrel, body, Blast, BlastWeaponLevel, 0f, avoidable: false);

            if (!IsDead(body) && body.TryGetComponent<ClientEnemyAiComponent>(out _))
                Combat.PushAway(barrel, body, center, 1f, 1f, BlastPitch);
        }

        foreach (var other in world.Logic.Devices.Where(device => IsBarrel(device) && device != barrel && !IsDead(device)).ToList())
            if (Combat.PositionOf(other) is Vector3 position
                && Vector3.Distance(position + Vector3.UnitY * BlastHeight, center) - BlastHeight <= BlastRange)
                LightFuse(other, now + HitFuse);

        BlastVoxels(barrel, center, BlastRange, (_, falloff) => BlastDigLevel * falloff);
    }

    public void Explode(Entity marker, FtueBlast blast)
    {
        if (!marker.TryGetComponent<TransformComponent>(out var transform))
            return;

        var center = transform.Position + Vector3.UnitY * blast.OffsetY;

        connections.BroadcastToAll(new AoETriggered
        {
            SourceId = Util.ComputeCrc32(blast.Effect),
            Shape = (uint)(blast.Duration * BlastDurationUnits),
            Position = center,
            Direction = Direction(Forward(transform))
        });
        Console.WriteLine($"[Logic] {marker.Name}#{marker.Id} exploded at {center}");

        if (blast.Attack is { } attack)
        {
            var ability = new CreatureAbility(attack, Util.ComputeCrc32(attack), 0, blast.Range, 0f, 0f, 0f, 0f, 1f, []);

            foreach (var body in Bodies())
            {
                if (Combat.PositionOf(body) is not Vector3 position || IsDead(body)
                    || Vector3.Distance(Combat.NearestBodyPoint(position, center), center) > blast.Range)
                    continue;

                Combat.CreatureAttack(ai, connections, world, marker, body, ability, BlastWeaponLevel, 0f, avoidable: false);

                if (!IsDead(body) && body.TryGetComponent<ClientEnemyAiComponent>(out _))
                    Combat.PushAway(marker, body, center, 1f, 1f, BlastPitch);
            }
        }

        if (blast.Dig <= 0f)
            return;

        var ground = (int)MathF.Floor(transform.Position.Y);

        BlastVoxels(marker, center, blast.Range, (voxel, falloff) =>
            !blast.DigGround && voxel.Y < ground || !blast.DigCovered && world.ChunkManager.GetVoxel(new Vector3Int(voxel.X, voxel.Y + 1, voxel.Z)) == WorldChunk.Air
                ? null
                : blast.DigFalloff ? blast.Dig * falloff : blast.Dig);
    }

    private List<Entity> Bodies() => connections.GetAllConnections()
        .Where(connection => connection.IsPlayerInitialized)
        .Select(connection => connection.PlayerEntity)
        .Concat(world.EntityManager.Entities.Where(entity => entity.TryGetComponent<ClientEnemyAiComponent>(out _)))
        .Distinct()
        .ToList();

    private void BlastVoxels(Entity source, Vector3 center, float range, Func<Vector3Int, float, float?> strength)
    {
        var (low, high) = (center - new Vector3(range), center + new Vector3(range));

        for (var x = (int)MathF.Floor(low.X); x <= high.X; x++)
            for (var y = (int)MathF.Floor(low.Y); y <= high.Y; y++)
                for (var z = (int)MathF.Floor(low.Z); z <= high.Z; z++)
                {
                    var distance = Vector3.Distance(new Vector3(x + 0.5f, y + 0.5f, z + 0.5f), center);

                    if (distance <= range && strength(new Vector3Int(x, y, z), 1f - distance / range) is { } level)
                        RunActionListReceived.BlastVoxel(world, connections, source.Id, new Vector3Int(x, y, z), level, BlastMiningTier);
                }
    }

    private void UpdateTurret(Entity device, DateTime now)
    {
        if (!device.TryGetComponent<TransformComponent>(out var transform) || !CreatureAiTable.TryGetProjectile(DartAction, out var launch))
            return;

        if (!_turrets.TryGetValue(device.Id, out var turret))
            _turrets[device.Id] = turret = new Turret();

        var forward = Forward(transform);

        if (turret.LaunchAt is { } launchAt && now >= launchAt)
        {
            turret.LaunchAt = null;

            var muzzle = transform.Position + Vector3.UnitY * launch.Offset.Y + new Vector3(forward.X, 0f, forward.Z) * launch.Offset.Z;
            ai.Projectiles.Launch(device, null, transform.Position, transform.YawDegrees, muzzle + forward, Dart, launch, now, hitsAnyone: true);
        }

        if (now < turret.NextShot || !(world.Logic.IsDriven(device) ? world.Logic.IsSignalled(device) : SeesTarget(device, transform.Position, forward)))
            return;

        turret.NextShot = now.AddSeconds(TurretCycle);
        turret.LaunchAt = now.AddSeconds(TurretWindUp);

        ShowAbility(device, Dart, transform.Position, forward);
    }

    public void ShowAbility(Entity device, CreatureAbility ability, Vector3 position, Vector3 forward)
        => connections.BroadcastToAll(new EntityPerformedAbility
        {
            EntityId = device.Id,
            PerformerKey = PerformerKey,
            PropertiesCrc = ability.PropertiesCrc,
            Position = position,
            Direction = Direction(forward),
            Power = 1f,
            Impact = new AbilityTarget { Flag = true },
            ActionCrc = ability.ActionCrc,
            Flag = true
        });

    private void UpdateFireworkLauncher(Entity device, DateTime now)
    {
        if (_nextFireworks.TryGetValue(device.Id, out var next) && now < next
            || world.Logic.IsDriven(device) && !world.Logic.IsSignalled(device)
            || !connections.GetAllConnections().Any(connection => connection.IsPlayerInitialized)
            || !device.TryGetComponent<TransformComponent>(out var transform)
            || !device.TryGetComponent<ClientInventoryComponent>(out var inventory)
            || !CreatureAiTable.TryGetProjectile(FireworkAction, out var launch))
            return;

        var loaded = inventory.InventoryEntityList
            .Select(id => id != 0 && world.EntityManager.TryGetEntity(id, out var item) ? item : null)
            .FirstOrDefault(item => item is not null);

        if (loaded is null || !loaded.TryGetComponent<InventoryItemComponent>(out var stack) || stack.InventorySlotData.Name is not { } itemCrc)
            return;

        _nextFireworks[device.Id] = now.AddSeconds(FireworkCycle);

        var forward = Forward(transform);

        ShowAbility(device, Firework, transform.Position, forward);
        ai.Projectiles.LaunchCopy(device, transform.Position + Vector3.UnitY * launch.Offset.Y, forward, launch, itemCrc, loaded, now);
    }

    private bool SeesTarget(Entity device, Vector3 position, Vector3 forward)
    {
        var eye = position + Vector3.UnitY * BlastHeight;
        var targets = world.EntityManager.Entities.Where(entity => entity.TryGetComponent<ClientEnemyAiComponent>(out _));

        if (!device.TryGetComponent<ClientOwnerComponent>(out var owner) || owner.Owner is null)
            targets = targets.Concat(connections.GetAllConnections().Where(connection => connection.IsPlayerInitialized).Select(connection => connection.PlayerEntity));

        return targets.Any(entity => !IsDead(entity) && Combat.PositionOf(entity) is Vector3 body && InSight(eye, forward, body + Vector3.UnitY * AimHeight));
    }

    private bool InSight(Vector3 eye, Vector3 forward, Vector3 point)
    {
        var offset = point - eye;
        var distance = offset.Length();

        if (distance > TurretRange || distance < 0.001f)
            return false;

        var direction = offset / distance;

        if (MathF.Acos(Math.Clamp(Vector3.Dot(direction, forward), -1f, 1f)) * 180f / MathF.PI > TurretAngle / 2)
            return false;

        var own = Cell(eye);

        for (var step = SightStep; step < distance; step += SightStep)
        {
            var at = eye + direction * step;

            if (Cell(at) != own && SpawnFinder.IsSolidAt(world.ChunkManager, at))
                return false;
        }

        return true;
    }

    private void UpdateCage(Entity device, string creatureName, DateTime now)
    {
        if (!_cages.TryGetValue(device.Id, out var cage))
            _cages[device.Id] = cage = new Cage();

        if (cage.Creature is { } creature && (IsDead(creature) || !world.EntityManager.TryGetEntity(creature.Id, out _)))
        {
            cage.Creature = null;
            cage.NextSpawn = now + Combat.CorpseLifetime;
            Console.WriteLine($"[Logic] the creature of {device.Name}#{device.Id} is gone");
        }

        if (cage.Creature is null && now >= cage.NextSpawn && CageIsOpen(device))
            Spawn(device, cage, creatureName, now);

        world.Logic.SetActive(device, cage.Creature is not null);
    }

    private bool CageIsOpen(Entity device)
        => !(world.Info.Kind == SkySaga.Data.Entities.WorldKind.Island && !world.Info.IsCopy)
            && (world.Info.IsCopy && !world.Logic.IsDriven(device) || world.Logic.IsSignalled(device));

    private void Spawn(Entity device, Cage cage, string creatureName, DateTime now)
    {
        cage.NextSpawn = now + Combat.CorpseLifetime;

        if (!device.TryGetComponent<TransformComponent>(out var transform)
            || SpawnFinder.FindStandingPoint(world.ChunkManager, transform.Position, world.Definition.MapSizeChunks, CageMaxRadius, CageMinRadius) is not Vector3 position
            || world.SpawnCreature(creatureName, position) is not { Count: > 0 } entities)
        {
            Console.WriteLine($"[Logic] {device.Name}#{device.Id} found no place for {creatureName}");
            return;
        }

        cage.Creature = entities[^1];

        foreach (var entity in entities)
            connections.BroadcastToAll(new EntityAdd { Id = entity.Id, NameHash = Util.ComputeCrc32(entity.Name), SyncData = entity.GetSyncData(newEntity: true) });

        Console.WriteLine($"[Logic] {device.Name}#{device.Id} spawned {creatureName}#{cage.Creature.Id} at {position}");
    }

    private void Despawn(Cage cage)
    {
        if (cage.Creature is not { } creature)
            return;

        var removed = creature.TryGetComponent<ClientInventoryComponent>(out var inventory)
            ? inventory.InventoryEntityList.Where(id => id != 0).Append(creature.Id).ToList()
            : [creature.Id];

        foreach (var id in removed)
        {
            world.EntityManager.RemoveEntity(id);
            connections.BroadcastToAll(new EntityRemoved { Id = id });
        }
    }

    private static Vector3 Forward(TransformComponent transform)
    {
        var (yaw, pitch) = (transform.YawDegrees * MathF.PI / 180f, transform.PitchDegrees * MathF.PI / 180f);

        return new Vector3(MathF.Sin(yaw) * MathF.Cos(pitch), MathF.Sin(pitch), MathF.Cos(yaw) * MathF.Cos(pitch));
    }

    private static Vector3Int Direction(Vector3 direction)
        => new((int)MathF.Round(direction.X * DirectionScale), (int)MathF.Round(direction.Y * DirectionScale), (int)MathF.Round(direction.Z * DirectionScale));

    private static Vector3Int Cell(Vector3 position)
        => new((int)MathF.Floor(position.X), (int)MathF.Floor(position.Y), (int)MathF.Floor(position.Z));
}
