using SkySaga.Game.Database;
using System.Collections.Concurrent;
using System.Linq;

namespace SkySaga.Game.Managers.Entities;

public static class Combat
{
    private static readonly (float Input, float Output)[] PlayerVersusCreatureDamage =
        [(-30, 0), (-20, 20), (-10, 50), (0, 142), (10, 290), (20, 460), (30, 600), (40, 710), (60, 885), (80, 975), (100, 1000)];

    private static readonly (float Input, float Output)[] PlayerVersusPlayerDamage =
        [(-20, 65), (-10, 80), (0, 125), (10, 290), (20, 1050)];

    private static readonly int[] ArmourSlots =
    [
        (int)ClientEquippedItemComponent.Slot.Head,
        (int)ClientEquippedItemComponent.Slot.Torso,
        (int)ClientEquippedItemComponent.Slot.Legs,
        (int)ClientEquippedItemComponent.Slot.Arms,
    ];

    private const float BaseHealthRegenRate = 12.5f;
    private const float HealthRegenPauseTime = 7.5f;
    private const byte CharacterStateDodge = 7;

    public static readonly TimeSpan CorpseLifetime = TimeSpan.FromSeconds(5);

    private static readonly TimeSpan AssistWindow = TimeSpan.FromSeconds(15);

    private static readonly System.Runtime.CompilerServices.ConditionalWeakTable<Entity, ConcurrentDictionary<Guid, (DateTime At, uint? Weapon)>> Hits = [];

    private const float LootWitnessRange = 16f;

    private static bool IsNear(Entity? player, Entity target, float range)
        => player is not null && PositionOf(player) is Vector3 from && PositionOf(target) is Vector3 to && Vector3.Distance(from, to) <= range;

    private static List<PlayerConnection> Killers(PlayerConnection killer, Entity creature)
    {
        var now = DateTime.UtcNow;

        return Hits.TryGetValue(creature, out var hits)
            ? [.. killer.PlayerConnectionManager.GetAllConnections().Where(connection => connection == killer
                || connection.CharacterId is { } character && hits.TryGetValue(character, out var hit) && now - hit.At <= AssistWindow)]
            : [killer];
    }

    public static void ApplyMaxHealth(Entity entity)
    {
        if (entity.TryGetComponent<ClientHealthComponent>(out var health) && CombatStatTable.TryGetEntity(entity.Name, out var stats) && stats.Health > 0)
            health.MaxHP = (int)stats.Health;
    }

    public static void ActionStarted(PlayerConnection connection, uint actionListId)
    {
        if (ActionListAttackTable.Get(actionListId).Any(attack => ActionStatTable.Get(attack.EquippedAction).ConsumesChargeBar)
            && connection.PlayerEntity.TryGetComponent<ClientChargeBarComponent>(out var chargeBar))
        {
            var wasFull = chargeBar.IsFull;
            chargeBar.Empty();
            JobChallengeProgress.PowerBarConsumed(connection, wasFull);
        }
    }

    private static void DrainChargeBar(Entity player)
    {
        if (player.TryGetComponent<ClientChargeBarComponent>(out var chargeBar))
            chargeBar.Struck();
    }

    public static void PlayerAttack(PlayerConnection connection, uint actionListId, int targetEntityId, uint? usedItemCrc, Entity? usedItem = null)
    {
        var attacks = ActionListAttackTable.Get(actionListId);

        if (attacks.Count > 0)
            PlayerStrike(connection, attacks, attacks.Max(attack => ActionStatTable.Get(attack.EquippedAction).WeaponLevelModifier), targetEntityId, usedItemCrc, usedItem, null, usedItemCrc, true);
    }

    public static void PlayerProjectileHit(PlayerConnection connection, uint actionListId, int targetEntityId, Projectiles.PlayerImpact impact)
    {
        List<ListAttack> attacks = [.. ActionListAttackTable.Get(actionListId).Select(attack => attack with
        {
            KnockbackDistance = impact.Launch.ImpactKnockbackDistance,
            KnockbackStrength = impact.Launch.ImpactKnockbackStrength
        })];

        if (attacks.Count > 0)
            PlayerStrike(connection, attacks, impact.Launch.ImpactWeaponLevel, targetEntityId, impact.LauncherCrc,
                impact.LauncherCrc != impact.ItemCrc ? impact.Launcher : null, impact.Position, impact.ItemCrc, impact.Launch.SplashRadius <= 0);
    }

    private static bool MayFight(PlayerConnection connection, int targetEntityId)
        => connection.WorldManager.Match is { } match ? match.MayFight(connection.PlayerEntity.Id, targetEntityId)
            : connection.WorldManager.IslandPvP.IsActive && targetEntityId != connection.PlayerEntity.Id && !connection.IsDown;

    private static void PlayerStrike(PlayerConnection connection, IReadOnlyList<ListAttack> attacks, float levelModifier, int targetEntityId, uint? usedItemCrc, Entity? usedItem, Vector3? blast,
        uint? knockbackItemCrc, bool avoidable)
    {
        var entityManager = connection.WorldManager.EntityManager;

        if (!entityManager.TryGetEntity(targetEntityId, out var target)
            || target.TryGetComponent<ClientPlayerAspectsComponent>(out _) && !MayFight(connection, targetEntityId)
            || connection.Ai.Devices.StrikeTarget(target)
            || !target.TryGetComponent<ClientHealthComponent>(out var health)
            || health.IsDead)
            return;

        var player = connection.PlayerEntity;
        var isPlayer = target.TryGetComponent<ClientPlayerAspectsComponent>(out _);

        var effect = Effect(attacks.Select(attack => attack.EntityAction));

        if (avoidable && !effect.HitsDodging && (connection.Ai.TryDodge(target, player) || isPlayer && IsDodging(target)))
            return;

        connection.Ai.Interrupt(target, effect);

        if (avoidable && connection.Ai.TryBlock(target, player))
        {
            Block(connection.Ai, connection.PlayerConnectionManager, player, target, usedItemCrc);
            return;
        }

        var hit = HitContext.Of(connection.WorldManager, player, target);
        var weaponLevel = AttackLevel(entityManager, player, usedItemCrc, usedItem, levelModifier, hit);
        var armourLevel = CharacterStats(target).ArmourLevel + EquipmentStats(entityManager, target, hit).ArmourLevel + (isPlayer ? 0 : CharacterStats(target).CreatureLevel);

        var damage = attacks.Sum(attack => attack.ForceZeroDamage
            ? 0
            : (int)MathF.Round(Lookup(isPlayer ? PlayerVersusPlayerDamage : attack.DamageLut ?? PlayerVersusCreatureDamage, weaponLevel - armourLevel)));

        var wasUnhurt = (health.SyncedFullHPValues ?? health.MaxHP) >= health.MaxHP;

        health.Damage(damage, HealthComponent.DamageReasonAttack, player.Id);

        if (isPlayer)
        {
            ItemWear.ArmourHit(entityManager, target, damage);
            DrainChargeBar(target);
            connection.WorldManager.Match?.Hurt(player.Id, target.Id, usedItemCrc);
            connection.WorldManager.IslandPvP.Struck(connection, target, usedItemCrc);
        }

        if (usedItem is not null)
            ItemWear.WeaponHit(usedItem, damage);

        if (blast is null && player.TryGetComponent<ClientChargeBarComponent>(out var chargeBar)
            && chargeBar.Gain(attacks.Max(attack => ChargeBarTable.HitGain(attack.EquippedAction, usedItemCrc)), DateTime.UtcNow))
            JobChallengeProgress.Simple(connection, "PowerBarFilled");

        connection.PlayerConnectionManager.BroadcastToAll(new HitOccurred
        {
            SourceEntityId = player.Id,
            TargetEntityId = target.Id,
            Amount = (uint)damage
        });

        connection.PlayerConnectionManager.BroadcastToAll(new CombatResult
        {
            AttackerEntityId = player.Id,
            VictimEntityId = target.Id,
            Position = PositionOf(target) ?? Vector3.Zero,
            Damage = (uint)damage
        });

        Console.WriteLine($"[Combat] player {player.Id} hit {target.Name}#{target.Id} with {attacks[0].EquippedAction}/{string.Join("+", attacks.Select(a => a.EntityAction))}: weapon {weaponLevel:0.##} armour {armourLevel:0.##} damage {damage}, hp {health.SyncedFullHPValues}/{health.MaxHP}");

        Perks.Hit(target);
        Recover(target, damage);

        foreach (var action in attacks.Select(attack => attack.EquippedAction).Distinct().SelectMany(PerkTable.AppliedByStrike).Distinct())
            Perks.Apply(target, action, sourceId: player.Id);

        if (!isPlayer)
            JobChallengeProgress.Attacked(connection, target, attacks[0].EquippedAction, blast is null && IsInAir(connection.WorldManager, player), IsInAir(connection.WorldManager, target));

        if (!isPlayer && damage > 0)
            ResourcePickups.SpawnHitLoot(connection, target);

        if (!isPlayer && connection.CharacterId is { } character)
            Hits.GetOrCreateValue(target)[character] = (DateTime.UtcNow, usedItemCrc);

        if (!health.IsDead && target.TryGetComponent<ClientEnemyAiComponent>(out _))
        {
            KnockBack(connection, player, target, attacks, knockbackItemCrc, blast);
            connection.Ai.Hit(target, player, damage);
        }
        else if (isPlayer && !health.IsDead)
            KnockBack(connection, player, target, attacks, knockbackItemCrc, blast);

        if (connection.Ai.Devices.StrikeBarrel(target) || !health.IsDead)
            return;

        if (isPlayer)
        {
            connection.PlayerConnectionManager.BroadcastToAll(new KillOccurred
            {
                SourceEntityId = player.Id,
                TargetEntityId = target.Id,
                Item = usedItemCrc is uint weaponCrc ? new InventoryItemRef { Kind = ItemTable.IndexOf(weaponCrc) } : new(),
                Kind = HealthComponent.DamageReasonAttack
            });
            return;
        }

        if (connection.Ai.Crumbles.Destroyed(target))
            return;

        if (connection.WorldManager.IsProtectedDevice(target))
        {
            health.Revive();
            return;
        }

        if (ResourcePickups.RemoveDevice(connection, target, placedOnly: false))
        {
            JobChallengeProgress.Killed(connection, target, usedItemCrc, false);

            if (connection.WorldManager.Landmarks.OwnerOf(target.Id) is not null)
                connection.Ai.ScheduleRespawn(target, DateTime.UtcNow);

            Console.WriteLine($"[Combat] {target.Name}#{target.Id} destroyed by player {player.Id}");
            return;
        }

        connection.PlayerConnectionManager.BroadcastToAll(new KillOccurred
        {
            SourceEntityId = player.Id,
            TargetEntityId = target.Id
        });

        Console.WriteLine($"[Combat] {target.Name}#{target.Id} killed by player {player.Id}");
        GameEvents.Record("combat.kill", connection.WorldManager.Info.Id, connection.CharacterId, new { creature = target.Name });

        var killers = Killers(connection, target);

        JobChallengeProgress.Killed(connection, target, usedItemCrc, wasUnhurt);

        foreach (var helper in killers.Where(helper => helper != connection))
            JobChallengeProgress.Assisted(helper, target, Hits.TryGetValue(target, out var hits) && hits.TryGetValue(helper.CharacterId!.Value, out var last) ? last.Weapon : null);

        JobExperience.Killed(target, killers);

        foreach (var witness in killers.Union(connection.PlayerConnectionManager.GetAllConnections().Where(other => !other.IsDown && IsNear(other.PlayerEntity, target, LootWitnessRange))))
            ResourcePickups.SpawnCreatureLoot(witness, target);
    }

    public static void CreatureProjectileHit(AiManager ai, PlayerConnectionManager connections, IWorldManager worldManager, Entity creature, Entity player, CreatureAbility ability, ProjectileLaunch launch)
        => CreatureAttack(ai, connections, worldManager, creature, player, ability, launch.ImpactWeaponLevel, launch.ImpactCreatureLevel,
            damageLut: creature.TryGetComponent<ClientLogicComponent>(out _) ? LogicDevices.DartDamage : null, launch: launch);

    public static void CreatureAttack(AiManager ai, PlayerConnectionManager connections, IWorldManager worldManager, Entity creature, Entity player, CreatureAbility ability,
        float? weaponLevelModifier = null, float? creatureLevelModifier = null, (float Input, float Output)[]? damageLut = null, bool avoidable = true, ProjectileLaunch? launch = null)
    {
        if (!player.TryGetComponent<ClientHealthComponent>(out var health) || health.IsDead)
            return;

        var creatureVictim = player.TryGetComponent<ClientEnemyAiComponent>(out _);

        var equipped = AttackEffectTable.GetEquipped(ability.Action);
        var effect = AttackEffectTable.Get(equipped.EntityAction);

        if (avoidable && !effect.HitsDodging && (creatureVictim ? ai.TryDodge(player, creature) : IsDodging(player)))
            return;

        ai.Interrupt(player, effect);

        if (creatureVictim && HitContext.Of(worldManager, creature, player).Biome.Equals(FriendlyBiome, StringComparison.OrdinalIgnoreCase))
            return;

        if (avoidable && ai.TryBlock(player, creature))
        {
            Block(ai, connections, creature, player, null);
            return;
        }

        var action = ActionStatTable.Get(ability.Action);
        var weaponLevel = CharacterStats(creature).WeaponLevel + (weaponLevelModifier ?? action.WeaponLevelModifier)
            + CharacterStats(creature).CreatureLevel + (creatureLevelModifier ?? action.CreatureLevelModifier);
        var armourLevel = CharacterStats(player).ArmourLevel
            + EquipmentStats(worldManager.EntityManager, player, HitContext.Of(worldManager, creature, player)).ArmourLevel
            + (creatureVictim ? CharacterStats(player).CreatureLevel : 0);
        var damage = (int)MathF.Round(Lookup(damageLut ?? (creatureVictim ? CreatureAiTable.CreatureDamageLut : CreatureAiTable.DamageLut), weaponLevel - armourLevel));

        health.Damage(damage, HealthComponent.DamageReasonAttack, creature.Id);

        if (!creatureVictim)
        {
            ItemWear.ArmourHit(worldManager.EntityManager, player, damage);
            DrainChargeBar(player);
        }

        connections.BroadcastToAll(new HitOccurred
        {
            SourceEntityId = creature.Id,
            TargetEntityId = player.Id,
            Amount = (uint)damage
        });

        connections.BroadcastToAll(new CombatResult
        {
            AttackerEntityId = creature.Id,
            VictimEntityId = player.Id,
            Position = PositionOf(player) ?? Vector3.Zero,
            Damage = (uint)damage
        });

        Console.WriteLine($"[Combat] {creature.Name}#{creature.Id} hit {(creatureVictim ? $"{player.Name}#{player.Id}" : $"player {player.Id}")} with {ability.Action}: weapon {weaponLevel:0.##} armour {armourLevel:0.##} damage {damage}, hp {health.SyncedFullHPValues}/{health.MaxHP}");

        Perks.Hit(player);
        Recover(player, damage);

        if (!health.IsDead)
        {
            var hit = HitContext.Of(worldManager, creature, player);
            var stats = CharacterStats(creature);
            var (factor, power) = launch is null
                ? (equipped.KnockbackDistance, equipped.KnockbackStrength)
                : (launch.ImpactKnockbackDistance, launch.ImpactKnockbackStrength);
            var travel = Knockback.Distance(stats.KnockbackDistance * factor, stats.KnockbackStrength * power,
                CharacterStats(player).KnockbackResistance + EquipmentStats(worldManager.EntityManager, player, hit).KnockbackResistance);

            Push(connections, player, PositionOf(creature) ?? Vector3.Zero, 0f, travel, equipped.KnockbackPitch, equipped.KnockbackYaw, effect.KnockbackRecovery);
        }

        if (!creatureVictim)
            return;

        if (!health.IsDead)
        {
            ai.Hit(player, creature, damage);
            return;
        }

        connections.BroadcastToAll(new KillOccurred
        {
            SourceEntityId = creature.Id,
            TargetEntityId = player.Id,
            Kind = HealthComponent.DamageReasonAttack
        });

        Console.WriteLine($"[Combat] {player.Name}#{player.Id} killed by {creature.Name}#{creature.Id}");
    }

    private static AttackEffect Effect(IEnumerable<string> entityActions)
    {
        var effects = entityActions.Select(AttackEffectTable.Get).ToList();
        return new AttackEffect(effects.Any(effect => effect.HitsDodging), effects.Any(effect => effect.KnockbackRecovery), [.. effects.SelectMany(effect => effect.Cancels)]);
    }

    private static bool IsDodging(Entity player)
        => player.TryGetComponent<ClientCharacterStateComponent>(out var state) && state.CharacterStateId == CharacterStateDodge;

    private static void Recover(Entity victim, int damage)
    {
        if (damage <= 0)
            return;

        var (perk, seconds) = AttackEffectTable.AttackedRecovery;
        Perks.ApplyPerk(victim, perk, seconds);
    }

    private static void Block(AiManager ai, PlayerConnectionManager connections, Entity attacker, Entity victim, uint? weaponCrc)
    {
        connections.BroadcastToAll(new CombatResult
        {
            AttackerEntityId = attacker.Id,
            VictimEntityId = victim.Id,
            Position = PositionOf(victim) ?? Vector3.Zero,
            Blocked = true
        });

        var (distance, strength) = AttackEffectTable.MinBlockKnockback;
        Push(connections, victim, PositionOf(attacker) ?? Vector3.Zero, 0f, Knockback.Distance(distance, strength, CharacterStats(victim).KnockbackResistance), 0f, 0f, true);
        Recover(victim, 1);
    }

    private static bool Push(PlayerConnectionManager connections, Entity target, Vector3 from, float attackerYaw, float travel, float pitch, float yaw, bool recovery)
    {
        if (!target.TryGetComponent<ClientPlayerAspectsComponent>(out _))
            return Knockback.Apply(target, from, attackerYaw, travel, pitch, yaw);

        if (travel <= 0 || PositionOf(target) is not Vector3 position)
            return false;

        connections.BroadcastToAll(Knockback.Impulse(target.Id, Knockback.Direction(position, from, attackerYaw, pitch, yaw) * Knockback.Speed(travel), recovery));

        Console.WriteLine($"[Combat] player {target.Id} pushed {travel:0.##} m at {Knockback.Speed(travel):0.##} m/s, pitch {pitch:0}");
        return true;
    }

    private static void KnockBack(PlayerConnection connection, Entity player, Entity target, IReadOnlyList<ListAttack> attacks, uint? usedItemCrc, Vector3? blast)
    {
        var entityManager = connection.WorldManager.EntityManager;
        var attack = attacks.MaxBy(entry => entry.KnockbackDistance * entry.KnockbackStrength);

        if (attack.KnockbackDistance <= 0 || (blast ?? PositionOf(player)) is not Vector3 attackerPosition)
            return;

        var hit = HitContext.Of(connection.WorldManager, player, target);
        var tool = usedItemCrc is uint crc ? ItemCombatStatTable.Get(crc, hit, player, []) : ItemCombatStats.None;
        var attacker = blast is null ? CharacterStats(player) : default;
        var attackerEquipment = blast is null ? EquipmentStats(entityManager, player, hit) : ItemCombatStats.None;
        var distance = (attacker.KnockbackDistance + attackerEquipment.KnockbackDistance + tool.KnockbackDistance) * attack.KnockbackDistance;
        var strength = (attacker.KnockbackStrength + attackerEquipment.KnockbackStrength + tool.KnockbackStrength) * attack.KnockbackStrength;
        var resistance = CharacterStats(target).KnockbackResistance + EquipmentStats(entityManager, target, hit).KnockbackResistance;
        var travel = Knockback.Distance(distance, strength, resistance);

        if (!Push(connection.PlayerConnectionManager, target, attackerPosition, connection.LookYaw, travel, attack.KnockbackPitch, attack.KnockbackYaw,
            AttackEffectTable.Get(attack.EntityAction).KnockbackRecovery))
            return;

        Console.WriteLine($"[Combat] {target.Name}#{target.Id} knocked back {travel:0.##} m (distance {distance:0.##}, strength {strength:0.##}, resistance {resistance:0.##}, pitch {attack.KnockbackPitch:0.##})");
    }

    internal static void Throw(AiManager ai, PlayerConnectionManager connections, Entity source, Entity player, string equippedAction, float pitchDegrees)
    {
        var equipped = AttackEffectTable.GetEquipped(equippedAction);
        var effect = AttackEffectTable.Get(equipped.EntityAction);
        var stats = CharacterStats(source);
        var travel = Knockback.Distance(stats.KnockbackDistance * equipped.KnockbackDistance, stats.KnockbackStrength * equipped.KnockbackStrength,
            CharacterStats(player).KnockbackResistance);

        ai.Interrupt(player, effect);
        Push(connections, player, PositionOf(source) ?? Vector3.Zero, 0f, travel, pitchDegrees, 0f, effect.KnockbackRecovery);
    }

    internal static void PushAway(Entity source, Entity target, Vector3 from, float distanceFactor, float strengthFactor, float pitchDegrees)
    {
        var stats = CharacterStats(source);
        var travel = Knockback.Distance(stats.KnockbackDistance * distanceFactor, stats.KnockbackStrength * strengthFactor, CharacterStats(target).KnockbackResistance);

        if (Knockback.Apply(target, from, 0f, travel, pitchDegrees, 0f))
            Console.WriteLine($"[Combat] {target.Name}#{target.Id} thrown {travel:0.##} m by {source.Name}#{source.Id}");
    }

    private const float FootHalfWidth = 0.3f;
    private const float GroundDistance = 0.25f;

    private static bool IsInAir(IWorldManager world, Entity body)
        => PositionOf(body) is Vector3 feet && !(from x in (float[])[-FootHalfWidth, FootHalfWidth]
            from z in (float[])[-FootHalfWidth, FootHalfWidth]
            select feet + new Vector3(x, -GroundDistance, z)).Any(below => SpawnFinder.IsSolidAt(world.ChunkManager, below));

    internal const float BodyHalfWidth = 0.5f;
    private const string FriendlyBiome = "NPCfriend";
    internal const float BodyHeight = 2f;

    internal static Vector3 NearestBodyPoint(Vector3 body, Vector3 from)
        => new(Math.Clamp(from.X, body.X - BodyHalfWidth, body.X + BodyHalfWidth),
            Math.Clamp(from.Y, body.Y, body.Y + BodyHeight),
            Math.Clamp(from.Z, body.Z - BodyHalfWidth, body.Z + BodyHalfWidth));

    internal static Vector3? PositionOf(Entity entity)
    {
        if (entity.TryGetComponent<SmoothedTransformComponent>(out var smoothed))
            return smoothed.Position;

        return entity.TryGetComponent<TransformComponent>(out var transform) ? transform.Position : null;
    }

    private static float AttackLevel(IMapEntityManager entityManager, Entity player, uint? usedItemCrc, Entity? usedItem, float actionModifier, HitContext hit)
    {
        if (usedItemCrc is uint toolCrc && IsDiggingTool(toolCrc) && ToolStatTable.TryGet(toolCrc, out var tool))
            return tool.DigLevel + actionModifier;

        var equipment = EquipmentStats(entityManager, player, hit);
        var weapon = usedItemCrc is uint crc ? ItemCombatStatTable.Get(crc, hit, player, ItemPerks.Of(usedItem) ?? []) : ItemCombatStats.None;

        return (CharacterStats(player).WeaponLevel + equipment.WeaponLevel + weapon.WeaponLevel) * equipment.FinalWeaponLevel * weapon.FinalWeaponLevel
            + (equipment.WeaponLevelModifier + weapon.WeaponLevelModifier + actionModifier) * equipment.FinalWeaponLevelModifier * weapon.FinalWeaponLevelModifier;
    }

    private static readonly uint DiggingToolTag = Util.ComputeCrc32("DiggingTool");

    private static bool IsDiggingTool(uint itemCrc)
        => ItemTagTable.TryGet(itemCrc, out var tags) && tags.Contains(DiggingToolTag);

    private static CombatStats CharacterStats(Entity entity)
        => CombatStatTable.TryGetEntity(entity.Name, out var stats) ? stats : default;

    private static ItemCombatStats EquipmentStats(IMapEntityManager entityManager, Entity entity, HitContext hit)
    {
        var sum = ItemCombatStats.None;

        if (!entity.TryGetComponent<ClientInventoryComponent>(out var inventory))
            return sum;

        foreach (var slot in ArmourSlots)
        {
            if (slot < inventory.InventoryEntityList.Count
                && entityManager.TryGetEntity(inventory.InventoryEntityList[slot], out var item)
                && !ItemWear.IsBroken(item)
                && item.TryGetComponent<InventoryItemComponent>(out var itemComponent)
                && itemComponent.InventorySlotData.Name is uint crc)
                sum = sum.With(ItemCombatStatTable.Get(crc, hit, entity, ItemPerks.Of(item) ?? []));
        }

        return sum;
    }

    public static (float PerSecond, float Pause) HealthRegeneration(IWorldManager world, Entity player)
    {
        var worn = EquipmentStats(world.EntityManager, player, HitContext.Of(world, player, player));
        return (BaseHealthRegenRate + worn.HealthRegenRate, HealthRegenPauseTime + worn.HealthRegenPause);
    }

    private static float Lookup((float Input, float Output)[] table, float input)
    {
        if (input <= table[0].Input)
            return table[0].Output;

        for (int i = 1; i < table.Length; i++)
        {
            if (input <= table[i].Input)
            {
                var (x0, y0) = table[i - 1];
                var (x1, y1) = table[i];
                return y0 + (y1 - y0) * (input - x0) / (x1 - x0);
            }
        }

        return table[^1].Output;
    }
}
