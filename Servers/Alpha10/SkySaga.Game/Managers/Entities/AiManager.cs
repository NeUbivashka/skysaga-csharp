using System.Linq;

namespace SkySaga.Game.Managers.Entities;

public class AiManager
{
    private static readonly TimeSpan UpdateInterval = TimeSpan.FromMilliseconds(100);
    private const float ReachTolerance = 0.01f;
    private static readonly uint DefaultPerformerKey = Util.ComputeCrc32("Default Performer");

    private const byte StateIdle = 0;
    private const byte StateWalk = 3;
    private const byte StateRun = 4;
    private const byte StateSprint = 5;
    private const byte StateSwim = 6;
    private const byte StateDodge = 7;
    private const uint DodgeRight = 2;
    private const uint DodgeBack = 4;
    private const uint DodgeLeft = 6;
    private const byte MentalNormal = 0;
    private const byte MentalSleep = 3;
    private const float DirectionScale = 64f;
    private const float InputSpeedScale = 8f;
    private const string MeleeTag = "ActionMelee";
    private const string ShieldBreakerTag = "ActionShieldBreaker";
    private const string KickTag = "ActionKick";
    private const string DefaultSpawnParams = "GenericFeatureSpawner";

    private readonly List<(DateTime Due, Entity Corpse)> _respawns = [];

    private const float ProjectileAimHeight = 1f;
    private const float Gravity = 20f;
    private const float MinSteer = 0.15f;
    private const string ProjectileTag = "ActionProjectile";
    private const string AlertTag = "EmoteAlert";
    private const string LostTag = "EmoteLost";
    private const string VictoryTag = "EmoteVictory";
    private const string TauntTag = "EmoteTaunt";
    private const string CombatIdleTag = "EmoteCombatIdle";
    private const string BroadcastTag = "EmoteBroadcast";
    private const string BlockTag = "ActionBlock";
    private const uint InterruptedRecovery = 1;
    private const float RecoveryTimeScale = 256f;
    private const float MaxRecoverySeconds = 10f;
    private const float EyeHeight = 1.2f;
    private const int TeleportAttempts = 24;
    private const int TeleportHeadroom = 2;
    private const float TeleportGap = 3f;
    private const float PathRadius = 24f;
    private const float LevelDrop = 1f;
    private const float EdgeLookAhead = 0.6f;
    private const float PathNodeReached = 0.3f;
    private const float PathGoalDrift = 1.5f;
    private const float FlightAngleStep = 45f;
    private const int PathSearchesPerTick = 3;
    private const uint MoodCalm = 0;
    private const uint MoodAngry = 1;
    private const uint MoodScared = 4;
    private const uint AudioSleeping = 0;
    private const uint AudioAttack = 1;
    private const uint AudioIdle = 2;
    private const uint AudioBroadcast = 3;
    private const uint AudioFleeing = 4;
    private const uint AudioRunning = 5;
    private const uint AudioTaunt = 6;
    private const uint AudioAlert = 7;
    private const uint AudioCircle = 8;
    private const uint AudioLost = 9;
    private const uint AudioWaking = 10;
    private const uint AudioSpawnAttack = 11;
    private static readonly uint UnstoppableTag = Util.ComputeCrc32("Unstoppable");
    private static readonly TimeSpan PathLifetime = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan PathRetry = TimeSpan.FromSeconds(1);
    private static readonly string[] AttackTags = ["ActionMelee", "ActionProjectile", "ActionShieldBreaker"];

    private static readonly Dictionary<byte, string> Footsteps = new()
    {
        [StateWalk] = "WalkingFootsteps",
        [StateRun] = "RunningFootsteps",
        [StateSprint] = "SprintingFootsteps",
        [StateSwim] = "Swim"
    };

    private readonly Dictionary<int, Brain> Brains = [];
    private readonly List<Sound> Sounds = [];
    private readonly Dictionary<int, (ActionStats Action, DateTime Until)> PlayerActions = [];
    private int _pathSearches;
    private readonly Dictionary<int, DateTime> InvisibleUntil = [];

    private readonly IWorldManager _worldManager;
    private readonly PlayerConnectionManager _playerConnectionManager;
    private readonly Random _random = new();
    private readonly Projectiles _projectiles;

    public Projectiles Projectiles => _projectiles;

    public LogicDevices Devices { get; }

    public TouchTraps Traps { get; }

    public CrumbleBlocks Crumbles { get; }

    public CreatureTouch CreatureTouch { get; }

    private DateTime _lastUpdate = DateTime.UtcNow;
    private readonly Dictionary<int, Vector3> _bodies = [];
    private readonly Dictionary<int, Entity> _targets = [];
    private readonly List<(Entity Entity, CreatureAi Ai, Vector3 Position)> _creatures = [];

    private enum SquadZone
    {
        Near,
        Far,
        OutOfCombat
    }

    private readonly record struct Sound(int SourceId, Vector3 Position, string Event);

    private sealed class Brain
    {
        public float FallSpeed;
        public required bool Free;
        public int TargetId;
        public AiReaction Mode;
        public DateTime HuntUntil;
        public DateTime NextAttack;
        public Attack? Current;
        public DateTime IdleSince;
        public DateTime? SleepAt;
        public DateTime? AsleepUntil;
        public Vector3? BackOffDirection;
        public bool Blocked;
        public float KeepRange;
        public required Vector3 Home;
        public required SpawnParams Spawn;
        public DateTime NextWander;
        public Vector3? WanderTarget;
        public bool ReturningHome;
        public bool JustHeard;
        public Entity? Greeted;
        public DateTime? TauntEndsAt;
        public int IgnoredTargetId;
        public DateTime IgnoreUntil;
        public bool CombatIdleDone;
        public CreatureAbility? Planned;
        public Vector3 DodgeDirection;
        public DateTime DodgeEndsAt;
        public DateTime NextDodge;
        public bool BroadcastPending;
        public DateTime NextBroadcast;
        public SquadZone Zone;
        public float HoldBearing;
        public DateTime HitAt;
        public DateTime NextAggro;
        public readonly System.Collections.Concurrent.ConcurrentDictionary<int, (float Amount, DateTime At)> Damage = [];
        public int SquadNear;
        public float CircleSide = 1f;
        public DateTime LastSummon = DateTime.MinValue;
        public int SummonerId;
        public DateTime LastTeleport = DateTime.MinValue;
        public uint? Audio;
        public List<Vector3>? Path;
        public Vector3 PathGoal;
        public DateTime PathUntil;
    }

    private sealed class Attack
    {
        public required CreatureAbility Ability;
        public required DateTime HitAt;
        public required DateTime StartedAt;
        public required DateTime EndsAt;
        public bool Resolved;
        public float Travelled;
        public bool ReachedRange;
        public bool Interrupted;
        public CreatureCombo? Combo;
        public int Step;

        public ComboStep? Next => Combo is not null && Step + 1 < Combo.Steps.Count ? Combo.Steps[Step + 1] : null;

        public DateTime NextAt => Combo is not null && Combo.Steps[Step].NextOnRecover && Resolved
            ? StartedAt.AddSeconds(Ability.ChargeTime + Ability.ActiveTime) : EndsAt;
    }

    public AiManager(IWorldManager worldManager, PlayerConnectionManager playerConnectionManager)
    {
        _worldManager = worldManager ?? throw new ArgumentNullException(nameof(worldManager));
        _playerConnectionManager = playerConnectionManager ?? throw new ArgumentNullException(nameof(playerConnectionManager));
        _projectiles = new Projectiles(worldManager, playerConnectionManager, this);
        Devices = new LogicDevices(worldManager, playerConnectionManager, this);
        Traps = new TouchTraps(worldManager, playerConnectionManager, this);
        Crumbles = new CrumbleBlocks(worldManager, playerConnectionManager);
        CreatureTouch = new CreatureTouch(worldManager, playerConnectionManager, this);
    }

    public void Disturb(Entity creature)
    {
        if (Brains.TryGetValue(creature.Id, out var brain))
            Wake(creature, brain, DateTime.UtcNow);
    }

    public void Hit(Entity creature, Entity attacker, int damage = 0)
    {
        if (!Brains.TryGetValue(creature.Id, out var brain) || !CreatureAiTable.TryGet(creature.Name, out var ai))
            return;

        Wake(creature, brain, DateTime.UtcNow);

        if (!attacker.TryGetComponent<ClientEnemyAiComponent>(out _) && !attacker.TryGetComponent<ClientPlayerAspectsComponent>(out _))
            return;

        var reaction = attacker.TryGetComponent<ClientEnemyAiComponent>(out _) && CreatureAiTable.TryGet(attacker.Name, out var attackerAi)
            ? ai.RelationTo(attackerAi)?.OnHit ?? AiReaction.Ignore
            : ai.ReactionsTo(attacker).OnHit;

        if (reaction is not (AiReaction.Aggressive or AiReaction.Scared))
            return;

        var now = DateTime.UtcNow;

        brain.HitAt = now;

        if (damage > 0)
            brain.Damage.AddOrUpdate(attacker.Id, (damage, now), (_, old) => (CreatureAiTable.Aggro.Remaining(old.Amount, now - old.At) + damage, now));

        if (reaction == AiReaction.Aggressive && brain.Mode == AiReaction.Aggressive && brain.TargetId != attacker.Id
            && creature.TryGetComponent<SmoothedTransformComponent>(out var transform)
            && _targets.GetValueOrDefault(brain.TargetId) is { } current
            && Aggro(transform, ai, brain, current, now) >= Aggro(transform, ai, brain, attacker, now))
        {
            brain.HuntUntil = now.AddSeconds(ai.HuntTimeAfterHit);
            return;
        }

        brain.TargetId = attacker.Id;
        brain.ReturningHome = false;
        brain.IgnoredTargetId = 0;
        brain.Mode = reaction;
        brain.HuntUntil = DateTime.UtcNow.AddSeconds(ai.HuntTimeAfterHit);
    }

    private float Aggro(TransformComponent transform, CreatureAi ai, Brain brain, Entity candidate, DateTime now)
    {
        if (Combat.PositionOf(candidate) is not Vector3 position)
            return 0f;

        var damage = brain.Damage.TryGetValue(candidate.Id, out var dealt) ? CreatureAiTable.Aggro.Remaining(dealt.Amount, now - dealt.At) : 0f;

        return CreatureAiTable.Aggro.Score(damage, Sees(transform.Position, position), Vector3.Distance(position, transform.Position), ai.SeenDistance);
    }

    private Entity MostThreatening(Entity self, TransformComponent transform, CreatureAi ai, Brain brain, Entity current, DateTime now)
    {
        if (now < brain.NextAggro || brain.Damage.IsEmpty)
            return current;

        brain.NextAggro = now.AddSeconds(1);

        var best = brain.Damage.Keys.Where(id => id != current.Id && !(id == brain.IgnoredTargetId && now < brain.IgnoreUntil))
            .Select(id => _targets.GetValueOrDefault(id)).OfType<Entity>()
            .Where(candidate => Combat.PositionOf(candidate) is Vector3 position
                && Vector3.Distance(position, transform.Position) <= MathF.Max(ai.SeenDistance, brain.KeepRange))
            .MaxBy(candidate => Aggro(transform, ai, brain, candidate, now));

        if (best is null || Aggro(transform, ai, brain, best, now) <= Aggro(transform, ai, brain, current, now))
            return current;

        Console.WriteLine($"[AiManager] {self.Name}#{self.Id} turns from {current.Id} to {best.Id}");
        brain.TargetId = best.Id;
        return best;
    }

    public bool TryDodge(Entity creature, Entity attacker)
    {
        var now = DateTime.UtcNow;

        if (!Brains.TryGetValue(creature.Id, out var brain) || !CreatureAiTable.TryGet(creature.Name, out var ai) || !ai.CanDodge
            || brain.AsleepUntil is not null || brain.Current is not null || now < brain.NextDodge
            || Random.Shared.NextDouble() * 100 >= ai.DodgeProbability
            || !creature.TryGetComponent<SmoothedTransformComponent>(out var transform) || Combat.PositionOf(attacker) is not Vector3 from)
            return false;

        var toAttacker = Horizontal(from - transform.Position);

        if (toAttacker.LengthSquared() > 0.0001f)
            Face(transform, Vector3.Normalize(toAttacker));

        var forward = Forward(transform.YawDegrees);
        var right = new Vector3(forward.Z, 0f, -forward.X);
        var kind = !ai.PrioritiseSideDodge ? DodgeBack : Random.Shared.Next(2) == 0 ? DodgeRight : DodgeLeft;

        brain.DodgeDirection = kind switch
        {
            DodgeRight => right,
            DodgeLeft => -right,
            _ => -forward
        };
        brain.DodgeEndsAt = now.AddSeconds(ai.DodgeDistance / ai.DodgeSpeed);
        brain.NextDodge = brain.DodgeEndsAt.AddSeconds(ai.MinTimeBetweenDodges);
        brain.Planned = null;

        Hit(creature, attacker);

        _playerConnectionManager.BroadcastToAll(new EntityDodged { EntityId = creature.Id, DodgeKind = kind });

        Console.WriteLine($"[AiManager] {creature.Name}#{creature.Id} dodges {(kind == DodgeRight ? "right" : kind == DodgeLeft ? "left" : "back")} from {attacker.Id}");
        return true;
    }

    public void PlayerSpawned(Entity player, bool respawn)
    {
        var seconds = respawn ? CreatureAiTable.Invisibility.Respawn : CreatureAiTable.Invisibility.Spawn;
        InvisibleUntil[player.Id] = DateTime.UtcNow.AddSeconds(seconds);

        Console.WriteLine($"[AiManager] player {player.Id} is invisible to creatures for {seconds:0.#} s after {(respawn ? "respawning" : "spawning")}");
    }

    private bool IsInvisible(int id, DateTime now) => InvisibleUntil.TryGetValue(id, out var until) && now < until;

    public void PlayerActionStarted(Entity player, ActionStats action)
        => PlayerActions[player.Id] = (action, action.HasTag(BlockTag) ? DateTime.MaxValue : DateTime.UtcNow.AddSeconds(action.Duration));

    public void PlayerActionCancelled(Entity player) => PlayerActions.Remove(player.Id);

    public void Interrupt(Entity victim, AttackEffect effect)
    {
        var now = DateTime.UtcNow;
        string action;

        if (Brains.TryGetValue(victim.Id, out var brain))
        {
            if (brain.Current is not { } current || now >= current.EndsAt
                || !Cancels(effect, victim, current.Ability.Tags, now < current.StartedAt.AddSeconds(current.Ability.ChargeTime), false))
                return;

            action = current.Ability.Action;
        }
        else
        {
            if (!PlayerActions.TryGetValue(victim.Id, out var current) || now >= current.Until || !Cancels(effect, victim, current.Action.Tags, true, true))
                return;

            action = current.Action.Name;
            PlayerActions.Remove(victim.Id);
        }

        var equipped = AttackEffectTable.GetEquipped(action);
        var seconds = Math.Clamp(equipped.MissTime, 0f, MaxRecoverySeconds);

        if (brain?.Current is { } attack)
        {
            attack.Resolved = true;
            attack.EndsAt = now.AddSeconds(seconds);
            attack.Interrupted = true;
        }

        _playerConnectionManager.BroadcastToAll(new EntityActionRecovery
        {
            EntityId = victim.Id,
            ActionId = DefaultPerformerKey,
            State = InterruptedRecovery,
            RecoveryTime = (uint)MathF.Round(seconds * RecoveryTimeScale)
        });

        if (equipped.VulnerablePerk is string perk)
            Perks.ApplyPerk(victim, perk, seconds);

        Console.WriteLine($"[AiManager] {action} of {victim.Name}#{victim.Id} is interrupted, recovers {seconds:0.##} s");
    }

    private static bool Cancels(AttackEffect effect, Entity victim, string[] tags, bool charging, bool isPlayer)
        => effect.Cancels.Any(rule => (charging || !rule.OnlyWhileCharging)
            && rule.Tags.Any(tag => tags.Contains(tag, StringComparer.OrdinalIgnoreCase))
            && Holds(rule.Condition, victim, isPlayer));

    private static bool Holds(string? condition, Entity victim, bool isPlayer)
    {
        var unstoppable = victim.TryGetComponent<TagsComponent>(out var tags) && tags.TagList.Contains(UnstoppableTag);

        return condition switch
        {
            null => true,
            "Condition_TargetUnstoppable" => unstoppable,
            "!Condition_TargetUnstoppable" => !unstoppable,
            "Condition_TargetStandardAi" => !isPlayer && !unstoppable,
            _ => false
        };
    }

    private void Audio(Entity entity, Brain brain, uint state, bool repeat = false)
    {
        if (brain.Audio == state && !repeat)
            return;

        brain.Audio = state;
        _playerConnectionManager.BroadcastToAll(new AiStateAudioEvent { EntityId = entity.Id, AudioState = state });
    }

    private static void Show(Entity entity, ClientEnemyAiComponent component, uint mood, int targetId)
    {
        component.MoodIndex = mood;
        component.TargetEntityId = targetId;

        if (!entity.TryGetComponent<ClientLookAtComponent>(out var look))
            return;

        look.LookAtEntityId = targetId;
        look.LookAtMode = targetId != 0 ? ClientLookAtComponent.ModeEntity : ClientLookAtComponent.ModeBody;
    }

    private static Gait GaitOf(CreatureAi ai) => new(MathF.Max(1f, ai.JumpHeight), ai.SwimSpeed > 0);

    private static Gait LevelGaitOf(CreatureAi ai) => GaitOf(ai) with { Drop = LevelDrop };

    public void PlayerActionEnded(Entity player)
    {
        if (PlayerActions.TryGetValue(player.Id, out var current) && !current.Action.HasTag(BlockTag))
            PlayerActions.Remove(player.Id);
    }

    private string[] TargetTags(int targetId, DateTime now)
        => PlayerActions.TryGetValue(targetId, out var current) && now < current.Until ? current.Action.Tags
            : Brains.TryGetValue(targetId, out var other) && other.Current is { } attack && now < attack.EndsAt ? attack.Ability.Tags
            : [];

    public bool TryBlock(Entity victim, Entity attacker)
        => Brains.ContainsKey(victim.Id) ? CreatureBlocks(victim, attacker) : PlayerBlocks(victim, attacker);

    private bool PlayerBlocks(Entity player, Entity attacker)
    {
        if (!PlayerActions.TryGetValue(player.Id, out var current) || !current.Action.HasTag(BlockTag) || DateTime.UtcNow >= current.Until
            || !CreatureAiTable.TryGetBlockAngle(current.Action.Name, out var angle)
            || !player.TryGetComponent<SmoothedTransformComponent>(out var transform) || Combat.PositionOf(attacker) is not Vector3 from
            || OffFacing(transform, from) is var off && off > angle / 2)
            return false;

        Console.WriteLine($"[AiManager] player {player.Id} blocks {attacker.Name}#{attacker.Id} with {current.Action.Name} ({off:0} deg off their facing)");
        return true;
    }

    private static float OffFacing(TransformComponent transform, Vector3 from)
    {
        var offset = Horizontal(from - transform.Position);

        return offset.LengthSquared() > 0.0001f
            ? MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(offset), Forward(transform.YawDegrees)), -1f, 1f)) * 180f / MathF.PI
            : 0f;
    }

    private bool CreatureBlocks(Entity creature, Entity attacker)
    {
        if (!Brains.TryGetValue(creature.Id, out var brain) || brain.Current is not { } current || !current.Ability.HasTag(BlockTag)
            || current.Interrupted || DateTime.UtcNow >= current.EndsAt
            || !CreatureAiTable.TryGetBlockAngle(current.Ability.Action, out var angle)
            || !creature.TryGetComponent<SmoothedTransformComponent>(out var transform) || Combat.PositionOf(attacker) is not Vector3 from)
            return false;

        var off = OffFacing(transform, from);

        if (off > angle / 2)
            return false;

        Hit(creature, attacker);

        Console.WriteLine($"[AiManager] {creature.Name}#{creature.Id} blocks {attacker.Id} with {current.Ability.Action} ({off:0} deg off its facing)");
        return true;
    }

    public void Hear(Entity source, string sensoryEvent)
    {
        if (Combat.PositionOf(source) is Vector3 position)
            Sounds.Add(new Sound(source.Id, position, sensoryEvent));
    }

    public void Tick()
    {
        var now = DateTime.UtcNow;

        Knockback.Update(_worldManager, _playerConnectionManager, now);
        Perks.Update(now);

        if (now - _lastUpdate < UpdateInterval)
            return;

        var delta = (float)(now - _lastUpdate).TotalSeconds;
        _lastUpdate = now;

        RemoveCorpses(now);
        Crumbles.Tick(now);
        _projectiles.Update(now, delta);

        var players = _playerConnectionManager.GetAllConnections()
            .Select(connection => connection.PlayerEntity)
            .Where(player => player.TryGetComponent<ClientHealthComponent>(out var health) && !health.IsDead && Combat.PositionOf(player) is not null
                && !IsInvisible(player.Id, now))
            .ToList();

        foreach (var player in players)
            if (player.TryGetComponent<ClientCharacterStateComponent>(out var state) && Footsteps.TryGetValue(state.CharacterStateId, out var footsteps))
                Hear(player, footsteps);

        var sounds = Sounds.ToList();
        Sounds.Clear();

        var timeOfDay = TimeOfDay();

        AssignSquads(now);
        _pathSearches = PathSearchesPerTick;

        _bodies.Clear();
        _targets.Clear();
        _creatures.Clear();

        foreach (var player in players)
            _targets[player.Id] = player;

        foreach (var entity in _worldManager.EntityManager.Entities)
            if (entity.TryGetComponent<ClientEnemyAiComponent>(out _)
                && entity.TryGetComponent<SmoothedTransformComponent>(out var body)
                && !(entity.TryGetComponent<ClientHealthComponent>(out var bodyHealth) && bodyHealth.IsDead))
            {
                _bodies[entity.Id] = body.Position;
                _targets[entity.Id] = entity;

                if (CreatureAiTable.TryGet(entity.Name, out var bodyAi))
                    _creatures.Add((entity, bodyAi, body.Position));
            }

        foreach (var entity in _worldManager.EntityManager.Entities.ToList())
        {
            if (!entity.TryGetComponent<ClientEnemyAiComponent>(out var component)
                || !entity.TryGetComponent<SmoothedTransformComponent>(out var transform)
                || !CreatureAiTable.TryGet(entity.Name, out var ai))
                continue;

            if (!Brains.TryGetValue(entity.Id, out var brain))
                Brains[entity.Id] = brain = new Brain
                {
                    Home = _worldManager.MapSpawnOf(entity.Id)?.Position ?? transform.Position,
                    Spawn = CreatureAiTable.TryGetSpawnParams(_worldManager.MapSpawnOf(entity.Id)?.SpawnParams ?? DefaultSpawnParams, out var spawn) ? spawn : default,
                    NextWander = now.AddSeconds(Between(ai.IdleMin, ai.IdleMax)),
                    Free = !entity.TryGetComponent<CharacterStateComponent>(out var initial) || initial.CharacterMentalStateId == MentalNormal,
                    IdleSince = now
                };

            var dead = entity.TryGetComponent<ClientHealthComponent>(out var health) && health.IsDead;

            if (dead || Knockback.IsActive(entity.Id))
            {
                if (dead)
                    Show(entity, component, MoodCalm, 0);

                if (dead || brain.Current is { Interrupted: false })
                    brain.Current = null;

                Stop(entity);
                continue;
            }

            if (health is not null)
            {
                CreatureTouch.Touch(entity, health, transform.Position, now);

                if (health.IsDead || Knockback.IsActive(entity.Id))
                    continue;
            }

            if (Fall(transform, ai, brain, delta))
            {
                Stop(entity);
                continue;
            }

            if (now < brain.DodgeEndsAt)
            {
                Dodge(entity, transform, ai, brain, delta);
                continue;
            }

            if (brain.TargetId != 0 && ai.RunFromHealth > 0 && health is not null && health.MaxHP > 0
                && (health.SyncedFullHPValues ?? health.MaxHP) < ai.RunFromHealth * health.MaxHP)
                brain.Mode = AiReaction.Scared;

            Think(entity, component, transform, ai, brain, players, sounds, timeOfDay, now, delta);
            Show(entity, component, brain.TargetId == 0 ? MoodCalm : brain.Mode switch
            {
                AiReaction.Aggressive => MoodAngry,
                AiReaction.Scared => MoodScared,
                _ => MoodCalm
            }, brain.TargetId);
        }
    }

    private void Think(Entity entity, ClientEnemyAiComponent component, TransformComponent transform, CreatureAi ai, Brain brain,
        List<Entity> players, List<Sound> sounds, float timeOfDay, DateTime now, float delta)
    {
        if (brain.Current is { Interrupted: true } broken)
        {
            Stop(entity);

            if (now < broken.EndsAt)
                return;

            brain.Current = null;
        }

        if (brain.Current is Attack attack)
        {
            Lunge(entity, transform, ai, brain, attack, now, delta);

            if (CreatureAiTable.TryGetProjectile(attack.Ability.Action, out var launch) && !attack.Resolved && now >= attack.HitAt)
            {
                attack.Resolved = true;

                if (TargetPosition(brain) is Vector3 aim)
                    _projectiles.Launch(entity, _targets.GetValueOrDefault(brain.TargetId), transform.Position, transform.YawDegrees, aim + Vector3.UnitY * ProjectileAimHeight, attack.Ability, launch, now);
            }

            if (CreatureAiTable.TryGetSummon(attack.Ability.Action, out var summon) && !attack.Resolved && now >= attack.HitAt)
            {
                attack.Resolved = true;
                Summon(entity, transform, ai, brain, summon, now);
            }

            if (CanTeleport(attack.Ability) && !attack.Resolved && now >= attack.HitAt)
            {
                attack.Resolved = true;
                TeleportToTarget(entity, transform, ai, brain, now);
            }

            if (IsMelee(attack.Ability) && !attack.Resolved && now >= attack.HitAt)
            {
                var victim = _targets.GetValueOrDefault(brain.TargetId);

                if (victim is not null && Combat.PositionOf(victim) is Vector3 victimPosition && InHitArea(transform, attack.Ability, victimPosition, attack.ReachedRange))
                {
                    attack.Resolved = true;
                    Combat.CreatureAttack(this, _playerConnectionManager, _worldManager, entity, victim, attack.Ability);
                }
                else if (now >= attack.StartedAt.AddSeconds(attack.Ability.HitEndTime))
                {
                    attack.Resolved = true;
                    var aimed = victim is not null && Combat.PositionOf(victim) is Vector3 missed ? missed : transform.Position;
                    var off = Horizontal(aimed - transform.Position);
                    var missAngle = off.LengthSquared() < 0.0001f ? 0f
                        : MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(off), Forward(transform.YawDegrees)), -1f, 1f)) * 180f / MathF.PI;
                    Console.WriteLine($"[AiManager] {entity.Name}#{entity.Id} misses {brain.TargetId} with {attack.Ability.Action}: "
                        + $"distance {Vector3.Distance(Combat.NearestBodyPoint(aimed, transform.Position), transform.Position):0.##} (reach {attack.Ability.HitReach:0.##}), "
                        + $"height {aimed.Y - transform.Position.Y:0.##}, angle {missAngle:0} (arc {attack.Ability.Motion.Arc:0}), lunge {attack.Travelled:0.##}");
                }
            }

            if (attack.Next is { } next && now >= attack.NextAt && TargetPosition(brain) is Vector3 following)
            {
                var toFollowing = Horizontal(following - transform.Position);
                Face(transform, toFollowing);
                Perform(entity, transform, brain, next.Ability, toFollowing, 0, now, attack.Combo, attack.Step + 1);
                return;
            }

            if (now < attack.EndsAt)
                return;

            brain.Current = null;

            if (IsAttack(attack.Ability))
            {
                var crowd = Math.Max(0, brain.SquadNear - ai.MinNumForAttackTimeModification);
                brain.NextAttack = now.AddSeconds((ai.NextAttackMinTime + _random.NextDouble() * (ai.NextAttackMaxTime - ai.NextAttackMinTime))
                    * (1 + ai.AttackTimeModifier * crowd));
                brain.CircleSide = _random.Next(2) == 0 ? -1f : 1f;
                brain.BackOffDirection = ai.BackOff is null || TargetPosition(brain) is not Vector3 from
                    ? null
                    : BackOffDirection(ai, Horizontal(transform.Position - from));
            }
        }

        if (brain.TargetId != 0 && !_targets.ContainsKey(brain.TargetId)
            && _worldManager.EntityManager.TryGetEntity(brain.TargetId, out var fallen)
            && fallen.TryGetComponent<ClientHealthComponent>(out var fallenHealth) && fallenHealth.IsDead)
        {
            var aggressive = brain.Mode == AiReaction.Aggressive;
            Forget(component, brain, now);

            if (aggressive && Emote(entity, transform, ai, brain, VictoryTag, 0, now))
                return;
        }

        if (brain.AsleepUntil is DateTime asleepUntil)
        {
            if (now >= asleepUntil || players.Any(player => Distance(player, transform) <= ai.WakeDistance))
                Wake(entity, brain, now);
            else if (Heard(transform, ai, brain, sounds, ai.SleepHearingRanges, now) is null)
                return;
            else
                Wake(entity, brain, now);
        }

        if (brain.TargetId != 0 && now >= brain.HuntUntil && brain.Spawn.HomeRange > 0 && Horizontal(transform.Position - brain.Home).Length() > brain.Spawn.HomeRange)
        {
            Console.WriteLine($"[AiManager] {entity.Name}#{entity.Id} is {Horizontal(transform.Position - brain.Home).Length():0.#} m from home, returning");
            Forget(component, brain, now);
            brain.ReturningHome = true;
        }

        if (brain.ReturningHome)
        {
            var toHome = Horizontal(brain.Home - transform.Position);

            if (toHome.Length() > Math.Max(brain.Spawn.Roam, ai.RunSpeed * delta) && !brain.Blocked)
            {
                Audio(entity, brain, AudioIdle);
                Travel(entity, transform, ai, brain, brain.Home, 1f, ai.Speed(ai.ToTarget), State(ai.ToTarget), now, delta);
                return;
            }

            brain.ReturningHome = false;
            brain.Blocked = false;
            brain.IdleSince = now;
            brain.NextWander = now.AddSeconds(Between(ai.IdleMin, ai.IdleMax));
        }

        var hadTarget = brain.TargetId != 0;
        var hunted = brain.Mode == AiReaction.Aggressive;
        var target = Target(entity, transform, ai, brain, players, now) ?? Heard(transform, ai, brain, sounds, ai.HearingRanges, now);

        if (brain.Greeted is { } greeted)
        {
            brain.Greeted = null;

            if (target is null && Respond(entity, transform, ai, brain, greeted, now))
                return;
        }

        if (target is null || Combat.PositionOf(target) is not Vector3 targetPosition)
        {
            Stop(entity);

            if (hadTarget)
            {
                brain.IdleSince = now;
                brain.SleepAt = null;

                if (hunted)
                    Emote(entity, transform, ai, brain, LostTag, ai.LostTime, now);

                return;
            }

            Rest(entity, ai, brain, timeOfDay, now);

            Audio(entity, brain, brain.AsleepUntil is null ? AudioIdle : AudioSleeping);

            if (brain.AsleepUntil is null)
                Wander(entity, transform, ai, brain, now, delta);

            return;
        }

        brain.SleepAt = null;
        brain.WanderTarget = null;

        var offset = Horizontal(targetPosition - transform.Position);
        var distance = offset.Length();
        var toTarget = distance > 0.0001f ? offset / distance : Forward(transform.YawDegrees);

        if (!hadTarget && brain.Mode == AiReaction.Aggressive)
        {
            Face(transform, toTarget);

            brain.BroadcastPending = true;

            if (Emote(entity, transform, ai, brain, AlertTag, ai.AlertTime, now))
                return;
        }

        if (brain.BroadcastPending)
        {
            brain.BroadcastPending = false;

            if (now >= brain.NextBroadcast && Emote(entity, transform, ai, brain, BroadcastTag, ai.BroadcastTime, now))
            {
                brain.NextBroadcast = now.AddSeconds(ai.BroadcastDelay);
                CallAllies(entity, transform, ai, target, now);
                return;
            }
        }

        if (brain.Mode == AiReaction.Scared)
        {
            if (brain.JustHeard)
            {
                brain.JustHeard = false;

                if (Respond(entity, transform, ai, brain, target, now))
                    return;
            }

            Audio(entity, brain, AudioFleeing);
            Flee(entity, transform, ai, brain, -toTarget, delta);
            return;
        }

        var ready = now >= brain.NextAttack;

        if (brain.BackOffDirection is Vector3 away)
        {
            if (!ready && distance < ai.NearRangeMin)
            {
                Move(entity, transform, ai, brain, away, ai.Speed(ai.BackOff!), State(ai.BackOff!), delta, LevelGaitOf(ai));

                if (ai.BackOffLookAtTarget)
                    Face(transform, toTarget);

                return;
            }

            brain.BackOffDirection = null;
        }

        var body = Combat.NearestBodyPoint(targetPosition, transform.Position);
        var reach = Vector3.Distance(body, transform.Position);
        var within = ai.Abilities.Where(IsMelee).Select(ability => ability.HitReach).DefaultIfEmpty(ai.IsRangedFighter ? ai.NearRangeMax : 1f).Min();

        if (ai.Abilities.Where(IsMelee).Any(ability => reach <= ability.HitReach))
        {
            brain.Blocked = false;
            brain.TauntEndsAt = null;
        }
        else if (brain.Blocked && Route(transform.Position, ai, brain, targetPosition, within, now) is Vector3 open && open != Vector3.Zero)
        {
            brain.Blocked = false;
            brain.TauntEndsAt = null;
        }

        var outsideTerritory = ai.IsTerritorial && brain.Spawn.HomeRange > 0
            && Horizontal(targetPosition - brain.Home).Length() > brain.Spawn.HomeRange;
        var immobilised = Perks.HasAppliedAny(entity.Id);
        var behaviour = brain.JustHeard ? AiBehaviour.SensoryEventResponse
            : !immobilised && ai.Abilities.Any(ability => CreatureAiTable.ImmobiliseTags.Any(ability.HasTag) && reach <= ability.AttackRange)
                ? AiBehaviour.Immobilise
            : (now - brain.LastTeleport).TotalSeconds > ai.TeleportCooldown && ai.Abilities.Any(CanTeleport)
                && !ai.Abilities.Any(ability => IsMelee(ability) && reach <= ability.HitReach)
                ? AiBehaviour.Teleport
            : brain.Blocked || outsideTerritory ? AiBehaviour.Taunt
            : ai.IsRangedFighter || brain.Zone != SquadZone.Near ? AiBehaviour.Ranged
            : AiBehaviour.Melee;

        brain.JustHeard = false;

        if (brain.TauntEndsAt is DateTime tauntEnd && now >= tauntEnd)
        {
            Console.WriteLine($"[AiManager] {entity.Name}#{entity.Id} cannot reach {brain.TargetId}, ignores it for {ai.IgnoreAfterTauntTime:0.#} s");
            brain.IgnoredTargetId = brain.TargetId;
            brain.IgnoreUntil = now.AddSeconds(ai.IgnoreAfterTauntTime);
            brain.Blocked = false;
            Forget(component, brain, now);
            Emote(entity, transform, ai, brain, LostTag, ai.LostTime, now);
            return;
        }

        var targetTags = TargetTags(target.Id, now);
        var healthFraction = entity.TryGetComponent<ClientHealthComponent>(out var ownHealth) && ownHealth.MaxHP > 0
            ? (ownHealth.SyncedFullHPValues ?? ownHealth.MaxHP) / (float)ownHealth.MaxHP
            : 1f;
        var selected = AbilitySelection.Select(ai, new SelectionContext(behaviour, reach, !brain.Blocked, targetTags,
            healthFraction, HasSpawnBudget(entity, ai, brain, now), (float)(now - brain.LastSummon).TotalSeconds, immobilised));

        var inSight = Sees(transform.Position, targetPosition);

        if (!inSight)
            selected = [.. selected.Where(ability => !CreatureAiTable.TryGetProjectile(ability.Action, out _))];

        if (brain.Zone != SquadZone.Near)
            selected = [.. selected.Where(ability => !IsMelee(ability))];

        var wait = (float)(brain.NextAttack - now).TotalSeconds;

        if (!ready && brain.Zone == SquadZone.Near && targetTags.Any(tag => AttackTags.Contains(tag))
            && selected.Where(ability => ability.HasTag(BlockTag)).Select(ability => (CreatureAbility?)ability).FirstOrDefault() is CreatureAbility shield)
        {
            Stop(entity);
            Face(transform, toTarget);
            Perform(entity, transform, brain, shield, toTarget, wait, now);
            return;
        }

        if (ready && (brain.Planned is not CreatureAbility planned || !selected.Contains(planned)))
            brain.Planned = selected.Count > 0 ? selected[_random.Next(selected.Count)] : null;

        var inReach = brain.Planned is CreatureAbility plan
            ? !IsAttack(plan) || reach <= plan.AttackRange
            : selected.Any(ability => IsAttack(ability) && reach <= ability.AttackRange);

        if (inReach)
        {
            Stop(entity);
            Face(transform, toTarget);

            if (ready && brain.Planned is CreatureAbility chosen)
            {
                brain.Planned = null;
                brain.CombatIdleDone = false;
                Perform(entity, transform, brain, chosen, toTarget, 0, now);

                if (behaviour == AiBehaviour.Taunt)
                    brain.TauntEndsAt = now.AddSeconds(chosen.Duration);
                else
                    brain.Blocked = false;
            }
            else
            {
                if (ai.CircleTarget && brain.Zone == SquadZone.Near && CircleDirection(transform.Position, ai, brain, toTarget) is Vector3 aside)
                {
                    Audio(entity, brain, AudioCircle);
                    Move(entity, transform, ai, brain, aside, ai.WalkSpeed, StateWalk, delta, LevelGaitOf(ai));
                }
                else
                    CombatIdle(entity, transform, ai, brain, now);
            }

            return;
        }

        if (behaviour == AiBehaviour.Taunt)
        {
            Stop(entity);
            Face(transform, toTarget);
            Taunt(entity, transform, ai, brain, ready, now);
            return;
        }

        if (brain.Zone != SquadZone.Near && !(ready && brain.Planned is CreatureAbility approach && IsAttack(approach)))
        {
            Audio(entity, brain, AudioCircle);
            Hold(entity, transform, ai, brain, targetPosition, toTarget, distance, now, delta);
            return;
        }

        var movement = ready ? ai.ToAttack : ai.ToTarget;
        Audio(entity, brain, AudioRunning);
        Travel(entity, transform, ai, brain, targetPosition, inSight ? within : 1f, ai.Speed(movement), State(movement), now, delta);
    }

    private bool Respond(Entity entity, TransformComponent transform, CreatureAi ai, Brain brain, Entity source, DateTime now)
    {
        if (Combat.PositionOf(source) is not Vector3 position)
            return false;

        var offset = Horizontal(position - transform.Position);
        var answers = AbilitySelection.Select(ai, new SelectionContext(AiBehaviour.SensoryEventResponse, offset.Length(), true, TargetTags(source.Id, now)))
            .Where(ability => !IsAttack(ability)).ToList();

        if (answers.Count == 0)
            return false;

        var direction = offset.LengthSquared() > 0.0001f ? Vector3.Normalize(offset) : Forward(transform.YawDegrees);

        Stop(entity);
        Face(transform, direction);
        Perform(entity, transform, brain, answers[_random.Next(answers.Count)], direction, 0, now);
        return true;
    }

    private bool Sees(Vector3 from, Vector3 to)
        => GroundPath.CanSee(_worldManager.ChunkManager, from + Vector3.UnitY * EyeHeight, to + Vector3.UnitY * EyeHeight);

    private void Travel(Entity entity, TransformComponent transform, CreatureAi ai, Brain brain, Vector3 destination, float within, float speed, byte state, DateTime now, float delta, Gait? gait = null)
    {
        if (Route(transform.Position, ai, brain, destination, within, now, gait) is not Vector3 direction)
        {
            brain.Blocked = true;
            Stop(entity);
            return;
        }

        if (direction == Vector3.Zero)
        {
            Stop(entity);
            return;
        }

        Move(entity, transform, ai, brain, direction, speed, state, delta, gait);
    }

    private Vector3? Route(Vector3 position, CreatureAi ai, Brain brain, Vector3 destination, float within, DateTime now, Gait? gait = null)
    {
        var stride = gait ?? GaitOf(ai);
        var chunks = _worldManager.ChunkManager;
        var goal = SpawnFinder.GroundBelow(chunks, destination, 0f) is float ground ? destination with { Y = ground } : destination;
        var direct = Horizontal(goal - position);
        var straight = direct.LengthSquared() > 0.0001f ? Vector3.Normalize(direct) : Vector3.Zero;

        if (direct.Length() > PathRadius)
            return straight;

        if (GroundPath.IsWalkable(chunks, position, goal, stride, within))
        {
            brain.Path = null;
            return straight;
        }

        if (brain.Path is null && now < brain.PathUntil && Vector3.Distance(brain.PathGoal, goal) <= PathGoalDrift)
            return null;

        if (brain.Path is null || now >= brain.PathUntil || brain.Path.Count == 0 || Vector3.Distance(brain.PathGoal, goal) > PathGoalDrift)
        {
            if (_pathSearches <= 0)
                return brain.Path is { Count: > 0 } ? Along(position, brain.Path) : Vector3.Zero;

            _pathSearches--;
            brain.Path = GroundPath.Find(chunks, position, goal, stride, within, PathRadius);
            brain.PathGoal = goal;
            brain.PathUntil = now + (brain.Path is null ? PathRetry : PathLifetime);
        }

        return brain.Path is null ? null : Along(position, brain.Path);
    }

    private Vector3? CircleDirection(Vector3 position, CreatureAi ai, Brain brain, Vector3 toTarget)
    {
        for (var attempt = 0; attempt < 2; attempt++)
        {
            var direction = new Vector3(toTarget.Z, 0f, -toTarget.X) * brain.CircleSide;

            if (GroundPath.Step(_worldManager.ChunkManager, position, position + direction * EdgeLookAhead, LevelGaitOf(ai)) is not null)
                return direction;

            brain.CircleSide = -brain.CircleSide;
        }

        return null;
    }

    private static Vector3 Along(Vector3 position, List<Vector3> path)
    {
        while (path.Count > 0 && Horizontal(path[0] - position).Length() <= PathNodeReached)
            path.RemoveAt(0);

        return path.Count == 0 ? Vector3.Zero : Vector3.Normalize(Horizontal(path[0] - position));
    }

    private void Flee(Entity entity, TransformComponent transform, CreatureAi ai, Brain brain, Vector3 away, float delta)
    {
        for (var turn = 0; turn < 4; turn++)
            foreach (var side in turn == 0 ? [0f] : new[] { brain.CircleSide, -brain.CircleSide })
            {
                var (sin, cos) = MathF.SinCos(turn * side * FlightAngleStep * MathF.PI / 180f);
                var direction = new Vector3(away.X * cos + away.Z * sin, 0f, away.Z * cos - away.X * sin);

                if (GroundPath.Step(_worldManager.ChunkManager, transform.Position, transform.Position + direction, GaitOf(ai)) is null)
                    continue;

                Move(entity, transform, ai, brain, direction, ai.RunSpeed, StateRun, delta);
                return;
            }

        Stop(entity);
    }

    private void AssignSquads(DateTime now)
    {
        var squads = new Dictionary<int, List<(Entity Entity, CreatureAi Ai, Brain Brain, Vector3 Position, float Priority)>>();

        foreach (var (id, brain) in Brains)
        {
            if (brain.TargetId == 0 || brain.Mode != AiReaction.Aggressive
                || !_worldManager.EntityManager.TryGetEntity(id, out var entity)
                || !CreatureAiTable.TryGet(entity.Name, out var ai)
                || !entity.TryGetComponent<SmoothedTransformComponent>(out var transform))
            {
                brain.Zone = SquadZone.Near;
                brain.SquadNear = 0;
                continue;
            }

            var hitRecently = now - brain.HitAt < TimeSpan.FromSeconds(ai.TimeForHitRecently);
            var priority = ai.Squad.AttackPriority + (hitRecently ? ai.Squad.HitRecently : 0);

            if (!squads.TryGetValue(brain.TargetId, out var squad))
                squads[brain.TargetId] = squad = [];

            squad.Add((entity, ai, brain, transform.Position, priority));
        }

        foreach (var (targetId, squad) in squads)
        {
            if (!_worldManager.EntityManager.TryGetEntity(targetId, out var target) || Combat.PositionOf(target) is not Vector3 targetPosition)
                continue;

            var ordered = squad
                .OrderByDescending(member => member.Priority)
                .ThenBy(member => member.Brain.Zone)
                .ThenBy(member => Horizontal(member.Position - targetPosition).Length())
                .ToList();
            var leader = ordered[0].Ai.Leader;
            var near = 0;
            var far = 0;
            var holders = new List<(Brain Brain, float Bearing)>();

            foreach (var (entity, ai, brain, position, _) in ordered)
            {
                var zone = SquadZone.Near;

                if (ai.HasZones)
                {
                    var best = float.MinValue;

                    foreach (var (candidate, score, open) in new[]
                             {
                                 (SquadZone.Near, ai.Squad.NearZone, near < leader.DesiredNearFighters),
                                 (SquadZone.Far, ai.Squad.FarZone, far < leader.DesiredFarFighters),
                                 (SquadZone.OutOfCombat, ai.Squad.OutOfCombatZone, true)
                             })
                    {
                        if (open && score > best)
                            (zone, best) = (candidate, score);
                    }
                }

                if (zone == SquadZone.Near)
                    near++;
                else if (zone == SquadZone.Far)
                    far++;

                if (zone != brain.Zone)
                    Console.WriteLine($"[AiManager] {entity.Name}#{entity.Id} squad zone {zone} (target {targetId}, near {near}/{leader.DesiredNearFighters}, far {far}/{leader.DesiredFarFighters})");

                brain.Zone = zone;

                if (zone != SquadZone.Near)
                {
                    var offset = Horizontal(position - targetPosition);
                    holders.Add((brain, MathF.Atan2(offset.X, offset.Z)));
                }
            }

            foreach (var member in squad)
                member.Brain.SquadNear = near;

            var spread = leader.MinAngleToNextAi * MathF.PI / 180f;
            var previous = float.NegativeInfinity;

            foreach (var (brain, bearing) in holders.OrderBy(holder => holder.Bearing))
            {
                brain.HoldBearing = MathF.Max(bearing, previous + spread);
                previous = brain.HoldBearing;
            }
        }
    }

    private void Hold(Entity entity, TransformComponent transform, CreatureAi ai, Brain brain, Vector3 targetPosition, Vector3 toTarget, float distance, DateTime now, float delta)
    {
        var inner = MathF.Min(ai.FarRangeMin, ai.FarRangeMax);
        var outer = MathF.Max(ai.FarRangeMin, ai.FarRangeMax);
        var wanted = brain.Zone == SquadZone.Far
            ? distance < inner || distance > outer ? (inner + outer) / 2 : distance
            : MathF.Max(distance, outer);
        var point = targetPosition + new Vector3(MathF.Sin(brain.HoldBearing), 0f, MathF.Cos(brain.HoldBearing)) * wanted;
        var toPoint = Horizontal(point - transform.Position);
        var speed = ai.Speed(ai.ToTarget);

        if (toPoint.Length() <= speed * delta)
        {
            Stop(entity);
            Face(transform, toTarget);
            return;
        }

        if (Route(transform.Position, ai, brain, point, 1f, now) is not Vector3 direction || direction == Vector3.Zero)
        {
            Stop(entity);
            Face(transform, toTarget);
            return;
        }

        Move(entity, transform, ai, brain, direction, speed, State(ai.ToTarget), delta);
    }

    private void Taunt(Entity entity, TransformComponent transform, CreatureAi ai, Brain brain, bool ready, DateTime now)
    {
        if (!ready || brain.TauntEndsAt is not null)
            return;

        brain.TauntEndsAt = now.AddSeconds(ai.TauntTime);
        Emote(entity, transform, ai, brain, TauntTag, ai.TauntTime, now);
    }

    private void CombatIdle(Entity entity, TransformComponent transform, CreatureAi ai, Brain brain, DateTime now)
    {
        if (brain.CombatIdleDone)
            return;

        brain.CombatIdleDone = true;

        var idles = ai.Tagged(CombatIdleTag).ToList();
        var wait = (float)(brain.NextAttack - now).TotalSeconds;

        if (idles.Count > 0 && wait > 0)
            Perform(entity, transform, brain, idles[_random.Next(idles.Count)], Forward(transform.YawDegrees), wait, now);
    }

    private int LiveMinions(int summonerId)
        => Brains.Count(pair => pair.Value.SummonerId == summonerId && _bodies.ContainsKey(pair.Key));

    private bool HasSpawnBudget(Entity entity, CreatureAi ai, Brain brain, DateTime now)
    {
        if ((now - brain.LastSummon).TotalSeconds < ai.SummonCooldown)
            return false;

        var limit = ai.Abilities
            .Select(ability => CreatureAiTable.TryGetSummon(ability.Action, out var summon)
                && CreatureAiTable.TryGetMinionSpawn(summon.SpawnParams, out var spawn) ? spawn.MaxCount : 0)
            .DefaultIfEmpty(0)
            .Max();

        return LiveMinions(entity.Id) < limit;
    }

    public Entity? Spawn(string name, Vector3 position, string spawnParams)
    {
        var entities = _worldManager.SpawnCreature(name, position);

        foreach (var entity in entities)
            _playerConnectionManager.BroadcastToAll(new EntityAdd { Id = entity.Id, NameHash = Util.ComputeCrc32(entity.Name), SyncData = entity.GetSyncData(newEntity: true) });

        if (entities.Count == 0 || !CreatureAiTable.TryGet(name, out var ai))
        {
            Console.WriteLine($"[AiManager] {name} could not be spawned at {position}.");
            return null;
        }

        var creature = entities[^1];
        var now = DateTime.UtcNow;

        Brains[creature.Id] = new Brain
        {
            Home = position,
            Spawn = CreatureAiTable.TryGetSpawnParams(spawnParams, out var spawn) ? spawn : default,
            NextWander = now.AddSeconds(Between(ai.IdleMin, ai.IdleMax)),
            Free = true,
            IdleSince = now
        };

        Console.WriteLine($"[AiManager] {spawnParams} spawns {name}#{creature.Id} at {position}.");
        return creature;
    }

    private static bool CanTeleport(CreatureAbility ability) => CreatureAiTable.TeleportTags.Any(ability.HasTag);

    private void TeleportToTarget(Entity entity, TransformComponent transform, CreatureAi ai, Brain brain, DateTime now)
    {
        brain.LastTeleport = now;

        if (TargetPosition(brain) is not Vector3 target)
            return;

        var farthest = ai.Abilities.Where(IsMelee).Select(ability => ability.HitReach).DefaultIfEmpty(ai.NearRangeMax).Min();

        for (var attempt = 0; attempt < TeleportAttempts; attempt++)
        {
            var place = target + Forward(Between(0f, 360f)) * Between(MathF.Min(TeleportGap, farthest), farthest);

            if (GroundPath.Footing(_worldManager.ChunkManager, place, new Gait(1f, false)) is not float ground
                || MathF.Abs(ground - transform.Position.Y) > ai.TeleportHeight)
                continue;

            place = place with { Y = ground };

            if (brain.Spawn.HomeRange > 0 && Horizontal(place - brain.Home).Length() > brain.Spawn.HomeRange
                || Enumerable.Range(0, TeleportHeadroom).Any(level => SpawnFinder.IsSolidAt(_worldManager.ChunkManager, place + Vector3.UnitY * level))
                || _bodies.Any(body => body.Key != entity.Id && Vector3.Distance(body.Value, place) < TeleportGap)
                || !Sees(place, target))
                continue;

            Console.WriteLine($"[AiManager] {entity.Name}#{entity.Id} teleports from {transform.Position} to {place}, {Vector3.Distance(place, target):0.#} m from {brain.TargetId}");
            transform.Position = place;
            Face(transform, Vector3.Normalize(Horizontal(target - place)));
            return;
        }

        Console.WriteLine($"[AiManager] {entity.Name}#{entity.Id} finds no place to teleport to");
    }

    private void Summon(Entity entity, TransformComponent transform, CreatureAi ai, Brain brain, Summon summon, DateTime now)
    {
        if (!CreatureAiTable.TryGetMinionSpawn(summon.SpawnParams, out var spawn)
            || !CreatureAiTable.TryGetCreatureList(summon.List, out var list))
            return;

        var tier = PlaceOf(entity.Name);
        var count = Math.Min(_random.Next(spawn.MinCount, spawn.MaxCount + 1), spawn.MaxCount - LiveMinions(entity.Id));
        var source = list;
        string? single = null;

        if (list.Category == "Random" && Pick(list, tier) is CreatureListEntry squad)
        {
            if (squad.IsList)
                CreatureAiTable.TryGetCreatureList(squad.Name, out source!);
            else
                single = squad.Name;
        }

        brain.LastSummon = now;

        for (var i = 0; i < count; i++)
        {
            var name = single ?? Draw(source, tier);

            if (name is null)
                continue;

            var angle = Between(spawn.MinAngle, spawn.MaxAngle) * (_random.Next(2) == 0 ? -1 : 1) + transform.YawDegrees;
            var place = transform.Position + Forward(angle) * Between(spawn.MinRadius, spawn.MaxRadius);

            if (SpawnFinder.GroundBelow(_worldManager.ChunkManager, place, spawn.MaxRadius) is not float ground)
                continue;

            foreach (var minion in _worldManager.SpawnCreature(name, place with { Y = ground }))
            {
                _playerConnectionManager.BroadcastToAll(new EntityAdd
                {
                    Id = minion.Id,
                    NameHash = Util.ComputeCrc32(minion.Name),
                    SyncData = minion.GetSyncData(newEntity: true)
                });

                if (!CreatureAiTable.TryGet(minion.Name, out var minionAi))
                    continue;

                Brains[minion.Id] = new Brain
                {
                    Home = place with { Y = ground },
                    Spawn = new SpawnParams(spawn.HomeRange, spawn.Roam),
                    NextWander = now.AddSeconds(Between(minionAi.IdleMin, minionAi.IdleMax)),
                    Free = true,
                    IdleSince = now,
                    SummonerId = entity.Id,
                    TargetId = brain.TargetId,
                    Mode = brain.TargetId != 0 ? AiReaction.Aggressive : AiReaction.Ignore,
                    HuntUntil = now.AddSeconds(minionAi.HuntTimeAfterHit),
                    JustHeard = brain.TargetId != 0
                };

                Console.WriteLine($"[AiManager] {entity.Name}#{entity.Id} summons {minion.Name}#{minion.Id} ({summon.Type}, {summon.List}, {tier.Difficulty}) for {brain.TargetId}");
            }
        }
    }

    private SpawnPlace PlaceOf(string name)
    {
        var (difficulty, worldType) = Tier(name);
        var spec = _worldManager.Definition.Spec;

        return new SpawnPlace(difficulty, worldType, MapSettings.BiomeOf(spec), MapSettings.AdventureOf(spec) ?? "");
    }

    private static (string Difficulty, string WorldType) Tier(string name)
    {
        var digits = name[(name.LastIndexOf('_') + 1)..];

        return int.TryParse(digits, out var tier)
            ? (tier switch { 0 => "Easy", 1 => "Medium", _ => "Hard" }, tier >= 3 ? "EndGame" : "-")
            : ("Medium", "-");
    }

    private CreatureListEntry? Pick(CreatureList list, SpawnPlace place)
    {
        var entries = list.Entries.Where(entry => entry.Matches(place)).ToList();
        var total = entries.Sum(entry => entry.Weight);

        if (total <= 0)
            return null;

        var roll = (float)_random.NextDouble() * total;

        foreach (var entry in entries)
        {
            roll -= entry.Weight;

            if (roll <= 0)
                return entry;
        }

        return entries[^1];
    }

    private string? Draw(CreatureList list, SpawnPlace place)
        => Pick(list, place) switch
        {
            { IsList: true } entry => CreatureAiTable.TryGetCreatureList(entry.Name, out var sub) ? Draw(sub, place) : null,
            { } entry => entry.Name,
            null => null
        };

    private void Lunge(Entity entity, TransformComponent transform, CreatureAi ai, Brain brain, Attack attack, DateTime now, float delta)
    {
        var elapsed = (float)(now - attack.StartedAt).TotalSeconds;
        var stage = IsMelee(attack.Ability) ? attack.Ability.StageAt(elapsed) : AttackMotion.None.Charge;
        var target = TargetPosition(brain);

        if (stage.Rotate && target is Vector3 facing)
            Face(transform, Horizontal(facing - transform.Position));

        var planned = attack.Ability.PlannedDistance(elapsed);
        var step = planned - attack.Travelled;
        attack.Travelled = planned;

        if (MathF.Abs(step) < 0.0001f)
        {
            Stop(entity);
            return;
        }

        if ((stage.StopWhenInRange || attack.Ability.Motion.Active.StopWhenInRange) && step > 0 && target is Vector3 aim)
        {
            var room = Vector3.Distance(Combat.NearestBodyPoint(aim, transform.Position), transform.Position) - attack.Ability.HitReach;

            if (room <= 0)
            {
                attack.ReachedRange = true;
                Stop(entity);
                return;
            }

            if (step >= room)
            {
                attack.ReachedRange = true;
                step = room;
            }
        }

        var direction = Forward(transform.YawDegrees) * MathF.Sign(step);
        var speed = MathF.Abs(step) / MathF.Max(delta, 0.001f);
        var next = transform.Position + direction * MathF.Abs(step);
        if (GroundPath.Step(_worldManager.ChunkManager, transform.Position, next, GaitOf(ai)) is not float groundY)
        {
            Stop(entity);
            return;
        }

        transform.Position = new Vector3(next.X, MathF.Max(groundY, transform.Position.Y), next.Z);
        SetMovement(entity, direction, speed, StateRun);
    }

    private static bool InHitArea(TransformComponent transform, CreatureAbility ability, Vector3 target, bool reachedRange)
    {
        if (!reachedRange && Vector3.Distance(Combat.NearestBodyPoint(target, transform.Position), transform.Position) > ability.HitReach + ReachTolerance)
            return false;

        var offset = Horizontal(target - transform.Position);

        if (offset.LengthSquared() < 0.0001f)
            return true;

        var angle = MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(offset), Forward(transform.YawDegrees)), -1f, 1f)) * 180f / MathF.PI;
        return angle <= ability.Motion.Arc / 2;
    }

    private static bool IsMelee(CreatureAbility ability) => ability.HasTag(MeleeTag) || ability.HasTag(ShieldBreakerTag) || ability.HasTag(KickTag);

    private static bool IsAttack(CreatureAbility ability)
        => IsMelee(ability) || ability.HasTag(ProjectileTag) || CreatureAiTable.TryGetProjectile(ability.Action, out _);

    private void Rest(Entity entity, CreatureAi ai, Brain brain, float timeOfDay, DateTime now)
    {
        var sleep = ai.SleepAt(timeOfDay);

        if (!brain.Free || !sleep.CanSleep)
        {
            brain.SleepAt = null;
            return;
        }

        brain.SleepAt ??= brain.IdleSince.AddSeconds(Between(sleep.IdleMin, sleep.IdleMax));

        if (now < brain.SleepAt)
            return;

        brain.AsleepUntil = now.AddSeconds(Between(sleep.SleepMin, sleep.SleepMax));
        brain.SleepAt = null;

        if (entity.TryGetComponent<CharacterStateComponent>(out var state))
            state.CharacterMentalStateId = MentalSleep;

        Console.WriteLine($"[AiManager] {entity.Name}#{entity.Id} falls asleep until {brain.AsleepUntil:HH:mm:ss}");
    }

    private void Wander(Entity entity, TransformComponent transform, CreatureAi ai, Brain brain, DateTime now, float delta)
    {
        if (brain.Spawn.Roam <= 0 || ai.WalkSpeed <= 0)
            return;

        if (brain.WanderTarget is null)
        {
            if (now < brain.NextWander)
                return;

            var angle = (float)(_random.NextDouble() * Math.PI * 2);
            var radius = brain.Spawn.Roam * MathF.Sqrt((float)_random.NextDouble());
            brain.WanderTarget = brain.Home + new Vector3(MathF.Sin(angle) * radius, 0f, MathF.Cos(angle) * radius);
            brain.Blocked = false;
        }

        var offset = Horizontal(brain.WanderTarget.Value - transform.Position);
        var step = ai.WalkSpeed * delta;

        if (offset.Length() <= step || brain.Blocked)
        {
            brain.WanderTarget = null;
            brain.Blocked = false;
            brain.NextWander = now.AddSeconds(Between(ai.IdleMin, ai.IdleMax));
            Stop(entity);
            return;
        }

        Travel(entity, transform, ai, brain, brain.WanderTarget.Value, 1f, ai.WalkSpeed, StateWalk, now, delta, LevelGaitOf(ai));
    }

    private void Wake(Entity entity, Brain brain, DateTime now)
    {
        if (brain.AsleepUntil is null)
            return;

        brain.AsleepUntil = null;
        brain.IdleSince = now;

        if (entity.TryGetComponent<CharacterStateComponent>(out var state))
            state.CharacterMentalStateId = MentalNormal;

        Audio(entity, brain, AudioWaking);

        Console.WriteLine($"[AiManager] {entity.Name}#{entity.Id} wakes up");
    }

    private Entity? Heard(TransformComponent transform, CreatureAi ai, Brain brain, List<Sound> sounds, float[] ranges, DateTime now)
    {
        foreach (var sound in sounds)
        {
            if (!CreatureAiTable.TryGetLoudness(sound.Event, out var loudness)
                || Vector3.Distance(sound.Position, transform.Position) > ranges[(int)loudness]
                || !_worldManager.EntityManager.TryGetEntity(sound.SourceId, out var source)
                || !source.TryGetComponent<ClientPlayerAspectsComponent>(out _)
                || IsInvisible(source.Id, now)
                || source.Id == brain.IgnoredTargetId && now < brain.IgnoreUntil)
                continue;

            var reactions = ai.ReactionsTo(source);

            if (!reactions.HearingEvents.Contains(sound.Event))
                continue;

            if (reactions.OnHearing == AiReaction.Friendly && brain.AsleepUntil is null)
                brain.Greeted = source;

            if (reactions.OnHearing is not (AiReaction.Aggressive or AiReaction.Scared))
                continue;

            brain.TargetId = source.Id;
            brain.Mode = reactions.OnHearing;
            brain.HuntUntil = now;
            brain.KeepRange = ranges[(int)loudness];
            brain.JustHeard = true;

            Console.WriteLine($"[AiManager] {ai.Name} hears {sound.Event} ({loudness}) of {source.Id} at {Vector3.Distance(sound.Position, transform.Position):0.#} m: {reactions.OnHearing}");

            return source;
        }

        return null;
    }

    private void CallAllies(Entity caller, TransformComponent from, CreatureAi ai, Entity target, DateTime now)
    {
        if (ai.EntityFamily is not string family)
            return;

        foreach (var entity in _worldManager.EntityManager.Entities)
        {
            if (entity.Id == caller.Id
                || !Brains.TryGetValue(entity.Id, out var brain) || brain.TargetId != 0 || brain.ReturningHome
                || !CreatureAiTable.TryGet(entity.Name, out var ally) || ally.EntityFamily != family
                || ally.OnHearing is not (AiReaction.Aggressive or AiReaction.Scared)
                || !entity.TryGetComponent<SmoothedTransformComponent>(out var transform)
                || entity.TryGetComponent<ClientHealthComponent>(out var health) && health.IsDead
                || target.Id == brain.IgnoredTargetId && now < brain.IgnoreUntil)
                continue;

            var range = (brain.AsleepUntil is null ? ally.HearingRanges : ally.SleepHearingRanges)[(int)AiLoudness.Loud];
            var distance = Vector3.Distance(transform.Position, from.Position);

            if (distance > range)
                continue;

            Wake(entity, brain, now);
            brain.TargetId = target.Id;
            brain.Mode = ally.OnHearing;
            brain.HuntUntil = now;
            brain.KeepRange = Combat.PositionOf(target) is Vector3 targetPosition
                ? MathF.Max(range, Vector3.Distance(targetPosition, transform.Position))
                : range;
            brain.JustHeard = true;

            Console.WriteLine($"[AiManager] {entity.Name}#{entity.Id} answers the call of {caller.Name}#{caller.Id} at {distance:0.#} m: {ally.OnHearing} on {target.Id}");
        }
    }

    private Vector3 BackOffDirection(CreatureAi ai, Vector3 away)
    {
        if (away.LengthSquared() < 0.0001f)
            return Vector3.Zero;

        var angle = Between(ai.BackOffMinAngle, ai.BackOffMaxAngle) * (_random.Next(2) == 0 ? -1 : 1) * MathF.PI / 180f;
        var direction = Vector3.Normalize(away);
        var (sin, cos) = MathF.SinCos(angle);

        return new Vector3(direction.X * cos - direction.Z * sin, 0f, direction.X * sin + direction.Z * cos);
    }

    private float Between(float min, float max) => min + (float)_random.NextDouble() * (max - min);

    private static byte State(string movementType) => movementType switch
    {
        "Walk" => StateWalk,
        "Sprint" => StateSprint,
        _ => StateRun
    };

    private static float Distance(Entity player, TransformComponent transform)
        => Vector3.Distance(Combat.PositionOf(player)!.Value, transform.Position);

    private bool Emote(Entity entity, TransformComponent transform, CreatureAi ai, Brain brain, string tag, float time, DateTime now)
    {
        var emotes = ai.Tagged(tag).ToList();

        if (emotes.Count == 0)
            return false;

        Perform(entity, transform, brain, emotes[_random.Next(emotes.Count)], Forward(transform.YawDegrees), time, now);
        return true;
    }

    private static void Forget(ClientEnemyAiComponent component, Brain brain, DateTime now)
    {
        brain.TargetId = 0;
        brain.Mode = AiReaction.Ignore;
        brain.BackOffDirection = null;
        brain.WanderTarget = null;
        brain.Planned = null;
        brain.TauntEndsAt = null;
        brain.IdleSince = now;
        component.TargetEntityId = 0;
    }

    private Vector3? TargetPosition(Brain brain)
        => _targets.GetValueOrDefault(brain.TargetId) is { } target ? Combat.PositionOf(target) : null;

    private static Vector3 Horizontal(Vector3 value) => new(value.X, 0f, value.Z);

    private Entity? Target(Entity self, TransformComponent transform, CreatureAi ai, Brain brain, List<Entity> players, DateTime now)
    {
        if (brain.Mode != AiReaction.Ignore)
        {
            var current = _targets.GetValueOrDefault(brain.TargetId);

            if (current is not null && Combat.PositionOf(current) is Vector3 position
                && (now < brain.HuntUntil || Vector3.Distance(position, transform.Position) <= MathF.Max(ai.SeenDistance, brain.KeepRange)))
                return brain.Mode == AiReaction.Aggressive ? MostThreatening(self, transform, ai, brain, current, now) : current;

            brain.TargetId = 0;
            brain.Mode = AiReaction.Ignore;
            brain.BackOffDirection = null;
            return null;
        }

        foreach (var player in players)
        {
            if (player.Id == brain.IgnoredTargetId && now < brain.IgnoreUntil)
                continue;

            var reactions = ai.ReactionsTo(player);

            if (Notice(transform, ai, brain, player, Combat.PositionOf(player)!.Value, reactions.OnCloseRange, reactions.OnSight, now))
                return player;
        }

        var sight = MathF.Max(ai.SeenDistance, ai.CloseDistance);

        foreach (var (other, otherAi, position) in _creatures)
        {
            if (other.Id == self.Id || other.Id == brain.IgnoredTargetId && now < brain.IgnoreUntil
                || Vector3.DistanceSquared(position, transform.Position) > sight * sight
                || ai.RelationTo(otherAi) is not RelationRule relation)
                continue;

            if (Notice(transform, ai, brain, other, position, relation.OnCloseRange, relation.OnSight, now))
                return other;
        }

        return null;
    }

    private bool Notice(TransformComponent transform, CreatureAi ai, Brain brain, Entity other, Vector3 position,
        AiReaction onCloseRange, AiReaction onSight, DateTime now)
    {
        var offset = position - transform.Position;
        var distance = offset.Length();
        offset.Y = 0f;

        var angle = offset.LengthSquared() > 0.0001f
            ? MathF.Acos(Math.Clamp(Vector3.Dot(Vector3.Normalize(offset), Forward(transform.YawDegrees)), -1f, 1f)) * 180f / MathF.PI
            : 0f;

        var close = distance <= ai.CloseDistance && angle <= ai.CloseAngle / 2;
        var reaction = close ? onCloseRange
            : distance <= ai.SeenDistance && angle <= ai.SeenAngle / 2 ? onSight
            : AiReaction.Ignore;

        if (reaction is not (AiReaction.Aggressive or AiReaction.Scared) || !close && !Sees(transform.Position, position))
            return false;

        brain.TargetId = other.Id;
        brain.Mode = reaction;
        brain.HuntUntil = now;
        brain.KeepRange = 0;

        Console.WriteLine($"[AiManager] {ai.Name} {(close ? "notices close" : "sees")} {other.Name}#{other.Id} at {distance:0.#} m, {angle:0} deg: {reaction}");

        return true;
    }

    private void Perform(Entity entity, TransformComponent transform, Brain brain, CreatureAbility ability, Vector3 direction, float time, DateTime now, CreatureCombo? running = null, int step = 0)
    {
        var combo = running ?? ability.Combo;

        if (running is null && combo is not null)
            ability = combo.Steps[0].Ability;

        brain.Current = new Attack
        {
            Combo = combo,
            Step = step,
            Ability = ability,
            StartedAt = now,
            HitAt = now.AddSeconds(ability.HitTime),
            EndsAt = now.AddSeconds(time > 0 ? time : ability.Duration)
        };

        if (AudioOf(ability) is uint audio)
            Audio(entity, brain, audio, repeat: true);

        _playerConnectionManager.BroadcastToAll(new EntityPerformedAbility
        {
            EntityId = entity.Id,
            PerformerKey = DefaultPerformerKey,
            PropertiesCrc = ability.PropertiesCrc == 0 ? null : ability.PropertiesCrc,
            Position = transform.Position,
            Direction = new Vector3Int((int)MathF.Round(direction.X * DirectionScale), 0, (int)MathF.Round(direction.Z * DirectionScale)),
            Power = 1f,
            Impact = new AbilityTarget { Flag = true },
            ActionCrc = ability.ActionCrc,
            Flag = true
        });

        Console.WriteLine($"[AiManager] {entity.Name}#{entity.Id} performs {ability.Action} ({string.Join(",", ability.Tags)}) target {brain.TargetId}{(combo is null ? "" : $", step {step + 1} of {combo.Name}")}");
    }

    private static uint? AudioOf(CreatureAbility ability)
        => CreatureAiTable.TryGetSummon(ability.Action, out _) ? AudioSpawnAttack
            : IsAttack(ability) ? AudioAttack
            : ability.HasTag(AlertTag) ? AudioAlert
            : ability.HasTag(LostTag) ? AudioLost
            : ability.HasTag(TauntTag) ? AudioTaunt
            : ability.HasTag(BroadcastTag) ? AudioBroadcast
            : null;

    private void Move(Entity entity, TransformComponent transform, CreatureAi ai, Brain brain, Vector3 direction, float speed, byte state, float delta, Gait? gait = null)
    {
        if (Avoid(entity.Id, brain, transform.Position, ai, direction) is not Vector3 free)
        {
            Stop(entity);
            return;
        }

        if (GroundPath.IsSwimming(_worldManager.ChunkManager, transform.Position))
        {
            speed = MathF.Min(speed, ai.SwimSpeed);
            state = StateSwim;
        }

        speed *= free.Length() * Perks.RunSpeedFactor(entity.Id);

        if (speed <= 0f)
        {
            Stop(entity);
            return;
        }

        direction = Vector3.Normalize(free);
        Face(transform, direction);

        var next = transform.Position + direction * speed * delta;
        if (GroundPath.Step(_worldManager.ChunkManager, transform.Position, next, gait ?? GaitOf(ai)) is not float groundY)
        {
            brain.Blocked = true;
            Stop(entity);
            return;
        }

        brain.Blocked = false;

        transform.Position = new Vector3(next.X, MathF.Max(groundY, transform.Position.Y), next.Z);

        SetMovement(entity, direction, speed, state);
    }

    private Vector3? Avoid(int id, Brain brain, Vector3 position, CreatureAi ai, Vector3 direction)
    {
        if (ai.AvoidanceRange <= 0)
            return direction;

        var steered = direction;

        foreach (var (otherId, other) in _bodies)
        {
            var toOther = Horizontal(other - position);
            var distance = toOther.Length();

            if (otherId == id || otherId == brain.TargetId || distance > ai.AvoidanceRange || distance < 0.0001f)
                continue;

            var away = toOther / distance;
            var push = 1f - distance / ai.AvoidanceRange;
            var ahead = Vector3.Dot(direction, away);

            steered -= away * push;

            if (ahead > 0)
            {
                var side = direction.X * away.Z - direction.Z * away.X >= 0 ? -1f : 1f;
                steered += new Vector3(-away.Z, 0f, away.X) * side * push * ahead;
            }
        }

        var length = steered.Length();

        if (length < MinSteer)
            return null;

        return length > 1f ? steered / length : steered;
    }

    private void Dodge(Entity entity, TransformComponent transform, CreatureAi ai, Brain brain, float delta)
    {
        var next = transform.Position + brain.DodgeDirection * ai.DodgeSpeed * delta;
        if (GroundPath.Step(_worldManager.ChunkManager, transform.Position, next, LevelGaitOf(ai)) is not float groundY)
        {
            brain.DodgeEndsAt = DateTime.MinValue;
            Stop(entity);
            return;
        }

        transform.Position = new Vector3(next.X, MathF.Max(groundY, transform.Position.Y), next.Z);
        SetMovement(entity, brain.DodgeDirection, ai.DodgeSpeed, StateDodge);
    }

    private static void Stop(Entity entity) => SetMovement(entity, Vector3.Zero, 0f, StateIdle);

    private static void SetMovement(Entity entity, Vector3 direction, float speed, byte state)
    {
        if (entity.TryGetComponent<ClientCharacterPhysicsComponent>(out var physics))
        {
            physics.InputMovementDirection = ((int)MathF.Round(direction.X * DirectionScale), 0, (int)MathF.Round(direction.Z * DirectionScale));
            physics.InputMovementSpeed = (uint)MathF.Round(speed * InputSpeedScale);
        }

        if (entity.TryGetComponent<CharacterStateComponent>(out var characterState))
            characterState.CharacterStateId = state;
    }

    private static void Face(TransformComponent transform, Vector3 direction)
    {
        if (direction.LengthSquared() > 0.0001f)
            transform.YawDegrees = MathF.Atan2(direction.X, direction.Z) * 180f / MathF.PI;
    }

    private static Vector3 Forward(float yawDegrees)
    {
        var yaw = yawDegrees * MathF.PI / 180f;
        return new Vector3(MathF.Sin(yaw), 0f, MathF.Cos(yaw));
    }

    private float TimeOfDay()
    {
        var timeOfDay = _worldManager.EntityManager.Entities
            .Select(entity => entity.TryGetComponent<ClientTimeOfDayComponent>(out var component) ? component : null)
            .FirstOrDefault(component => component is not null);

        return timeOfDay is null ? 0f : timeOfDay.CurrentTime(RakNet.RakNet.GetTime()) / (float)TimeOfDayComponent.DayLength;
    }

    private bool Fall(TransformComponent transform, CreatureAi ai, Brain brain, float delta)
    {
        var position = transform.Position;

        if (GroundPath.Footing(_worldManager.ChunkManager, position, GaitOf(ai) with { Climb = 0f }) is not float ground)
            return false;

        if (position.Y <= ground)
        {
            brain.FallSpeed = 0f;

            if (position.Y < ground)
                transform.Position = position with { Y = ground };

            return false;
        }

        brain.FallSpeed += Gravity * delta;
        transform.Position = position with { Y = MathF.Max(ground, position.Y - brain.FallSpeed * delta) };

        return true;
    }

    public void ScheduleRespawn(Entity entity, DateTime now)
    {
        if (_worldManager.MapSpawnOf(entity.Id) is { } home
            && CreatureAiTable.TryGetSpawnParams(home.SpawnParams ?? DefaultSpawnParams, out var spawn) && spawn.RespawnDelay is var (least, most))
            _respawns.Add((now + TimeSpan.FromSeconds(least + Random.Shared.NextSingle() * (most - least)), entity));
    }

    private void RemoveCorpses(DateTime now)
    {
        var corpses = _worldManager.EntityManager.Entities
            .Where(entity => entity.TryGetComponent<ClientEnemyAiComponent>(out _)
                && entity.TryGetComponent<ClientHealthComponent>(out var health)
                && health.IsDead
                && now - health.DiedUtc >= Combat.CorpseLifetime)
            .ToList();

        foreach (var corpse in corpses)
        {
            var removed = corpse.TryGetComponent<ClientInventoryComponent>(out var inventory)
                ? inventory.InventoryEntityList.Where(id => id != 0).Append(corpse.Id).ToList()
                : [corpse.Id];

            foreach (var id in removed)
            {
                _worldManager.EntityManager.RemoveEntity(id);
                _playerConnectionManager.BroadcastToAll(new EntityRemoved { Id = id });
            }

            Brains.Remove(corpse.Id);
            Knockback.Cancel(corpse.Id);
            CreatureTouch.Forget(corpse.Id);

            Console.WriteLine($"[AiManager] Removed the corpse of {corpse.Name}#{corpse.Id}.");

            ScheduleRespawn(corpse, now);
        }

        foreach (var respawn in _respawns.Where(respawn => respawn.Due <= now).ToList())
        {
            _respawns.Remove(respawn);

            foreach (var entity in _worldManager.RespawnMapCreature(respawn.Corpse))
            {
                _playerConnectionManager.BroadcastToAll(new EntityAdd
                {
                    Id = entity.Id,
                    NameHash = Util.ComputeCrc32(entity.Name),
                    SyncData = entity.GetSyncData(newEntity: true)
                });

                Console.WriteLine($"[AiManager] Respawned {entity.Name}#{entity.Id}.");
            }
        }
    }
}
