using System.Linq;

namespace SkySaga.Game.Managers.Entities;

public static class Knockback
{
    private const float MaxKnockbackStrength = 100f;
    private const float CurveFactor = 1f;
    private const float Gravity = 20f;
    private const float ImpulseDirectionScale = 64f;
    private const float ImpulseStrengthScale = 4f;

    private sealed class Flight
    {
        public required Vector3 Start;
        public required Vector3 Velocity;
        public required DateTime Started;
        public required bool Slides;
        public bool Shown;
    }

    private static readonly Dictionary<int, Flight> Active = [];

    private static readonly TimeSpan AbandonedAfter = TimeSpan.FromSeconds(10);

    public static float Distance(float distance, float strength, float resistance)
    {
        var share = Math.Clamp((strength - resistance) / MaxKnockbackStrength, 0f, 1f);
        return distance * MathF.Pow(share, CurveFactor);
    }

    public static float Speed(float distance) => MathF.Sqrt(distance * Gravity);

    public static Vector3 Direction(Vector3 target, Vector3 attackerPosition, float attackerYawDegrees, float pitchDegrees, float yawOffsetDegrees)
    {
        var away = target - attackerPosition;
        away.Y = 0f;

        var yaw = (away.LengthSquared() > 0.0001f ? MathF.Atan2(away.X, away.Z) : attackerYawDegrees * MathF.PI / 180f)
            + yawOffsetDegrees * MathF.PI / 180f;
        var pitch = pitchDegrees * MathF.PI / 180f;

        return new Vector3(MathF.Sin(yaw) * MathF.Cos(pitch), MathF.Sin(pitch), MathF.Cos(yaw) * MathF.Cos(pitch));
    }

    public static bool Apply(Entity target, Vector3 attackerPosition, float attackerYawDegrees, float distance, float pitchDegrees, float yawOffsetDegrees)
    {
        if (distance <= 0 || pitchDegrees < 0 || pitchDegrees > 90 || !target.TryGetComponent<SmoothedTransformComponent>(out var transform))
            return false;

        Active[target.Id] = new Flight
        {
            Start = transform.Position,
            Velocity = Direction(transform.Position, attackerPosition, attackerYawDegrees, pitchDegrees, yawOffsetDegrees) * Speed(distance),
            Started = DateTime.UtcNow,
            Slides = pitchDegrees == 0f
        };

        return true;
    }

    public static bool IsActive(int entityId) => Active.ContainsKey(entityId);

    public static void Cancel(int entityId) => Active.Remove(entityId);

    public static ApplyImpulse Impulse(int entityId, Vector3 velocity, bool recovery)
    {
        var speed = velocity.Length();
        var direction = velocity / speed * ImpulseDirectionScale;

        return new ApplyImpulse
        {
            EntityId = entityId,
            Direction = new Vector3Int((int)MathF.Round(direction.X), (int)MathF.Round(direction.Y), (int)MathF.Round(direction.Z)),
            Strength = (uint)MathF.Round(speed * ImpulseStrengthScale),
            Flag = recovery
        };
    }

    public static void Update(IWorldManager worldManager, PlayerConnectionManager connections, DateTime now)
    {
        foreach (var (entityId, flight) in Active.ToList())
        {
            if (now - flight.Started > AbandonedAfter)
            {
                Active.Remove(entityId);
                continue;
            }

            if (!worldManager.EntityManager.TryGetEntity(entityId, out var entity))
                continue;

            if (!entity.TryGetComponent<SmoothedTransformComponent>(out var transform))
            {
                Active.Remove(entityId);
                continue;
            }

            var time = (float)(now - flight.Started).TotalSeconds;

            if (flight.Slides)
            {
                Slide(worldManager, entityId, flight, transform, time);
                continue;
            }

            if (!flight.Shown)
            {
                flight.Shown = true;
                connections.BroadcastToAll(Impulse(entityId, flight.Velocity, recovery: false));
            }

            var position = flight.Start + flight.Velocity * time + new Vector3(0f, -Gravity * time * time / 2f, 0f);
            var horizontal = new Vector3(position.X, transform.Position.Y, position.Z);

            if (SpawnFinder.IsSolidAt(worldManager.ChunkManager, horizontal))
            {
                Land(worldManager, entityId, transform, transform.Position);
                continue;
            }

            var ground = GroundY(worldManager, position);

            if (ground is null && position.Y < 0f)
            {
                Active.Remove(entityId);
                continue;
            }

            if (flight.Velocity.Y - Gravity * time <= 0f && ground is float groundY && position.Y <= groundY)
            {
                Land(worldManager, entityId, transform, position);
                continue;
            }

            transform.Position = position;
        }
    }

    private static void Slide(IWorldManager worldManager, int entityId, Flight flight, TransformComponent transform, float time)
    {
        var speed = flight.Velocity.Length();
        var braking = Gravity / 2f;
        var end = speed / braking;
        var elapsed = MathF.Min(time, end);
        var position = flight.Start + Vector3.Normalize(flight.Velocity) * (speed * elapsed - braking * elapsed * elapsed / 2f);

        if (GroundPath.Step(worldManager.ChunkManager, transform.Position, position with { Y = transform.Position.Y }, new Gait(1f, true)) is not float ground)
        {
            Active.Remove(entityId);
            return;
        }

        transform.Position = position with { Y = ground };

        if (time >= end)
            Active.Remove(entityId);
    }

    private static void Land(IWorldManager worldManager, int entityId, TransformComponent transform, Vector3 position)
    {
        Active.Remove(entityId);
        transform.Position = new Vector3(position.X, GroundY(worldManager, position) ?? position.Y, position.Z);
    }

    private static float? GroundY(IWorldManager worldManager, Vector3 position)
        => SpawnFinder.GroundBelow(worldManager.ChunkManager, position, 0f);
}
