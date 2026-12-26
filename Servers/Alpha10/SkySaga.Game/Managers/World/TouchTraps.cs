using System.Linq;

namespace SkySaga.Game.Managers.World;

public sealed class TouchTraps(IWorldManager world, PlayerConnectionManager connections, AiManager ai)
{
    public const byte HazardousVoxel = 130;
    public const byte MagmaVoxel = 135;
    public const int MagmaDamage = 120;
    public static readonly TimeSpan SharedCooldown = TimeSpan.FromSeconds(1);

    private const string SpikePrefix = "Spike_Trap";
    private const string SpringPrefix = "Spring_Trap";
    private const string SpikeAction = "SpikeTrap";
    private const string SpringAction = "Spring_Trap";
    private const float SpringPitch = 90f;

    private static readonly CreatureAbility Spikes = new(SpikeAction, 0, Util.ComputeCrc32("Action_SpikeTrap"), 0f, 0f, 0f, 0f, 0f, 1f, []);
    private static readonly CreatureAbility Spring = new(SpringAction, Util.ComputeCrc32(SpringAction), Util.ComputeCrc32("Trap_SpringTrap"),
        1f, 0f, 1f, 3f, 0f, 1f, []);

    private readonly Dictionary<int, DateTime> _nextSpring = [];

    public bool Touch(Entity body, IEnumerable<Vector3Int> touched, DateTime now, bool cooldownPassed)
    {
        var cells = touched.Where(cell => world.ChunkManager.GetVoxel(cell) == HazardousVoxel).ToHashSet();

        if (cells.Count == 0)
            return false;

        var traps = world.EntityManager.Entities
            .Where(entity => IsTrap(entity) && entity.TryGetComponent<TransformComponent>(out var transform)
                && entity.TryGetComponent<ClientVoxelLinkComponent>(out var link)
                && link.GetWorldVoxels(transform.Position, transform.YawDegrees).Any(voxel => cells.Contains(voxel.Position)))
            .ToList();

        foreach (var spring in traps.Where(trap => trap.Name.StartsWith(SpringPrefix, StringComparison.Ordinal)))
            Launch(spring, body, now);

        if (!cooldownPassed || traps.Find(trap => trap.Name.StartsWith(SpikePrefix, StringComparison.Ordinal)) is not { } spikes)
            return false;

        Combat.CreatureAttack(ai, connections, world, spikes, body, Spikes, avoidable: false);
        return true;
    }

    private static bool IsTrap(Entity entity)
        => entity.Name.StartsWith(SpikePrefix, StringComparison.Ordinal) || entity.Name.StartsWith(SpringPrefix, StringComparison.Ordinal);

    private void Launch(Entity spring, Entity body, DateTime now)
    {
        if (_nextSpring.TryGetValue(spring.Id, out var next) && now < next || !spring.TryGetComponent<TransformComponent>(out var transform))
            return;

        _nextSpring[spring.Id] = now.AddSeconds(Spring.Duration);
        ai.Devices.ShowAbility(spring, Spring, transform.Position, Vector3.UnitZ);
        Combat.Throw(ai, connections, spring, body, SpringAction, SpringPitch);
    }
}
