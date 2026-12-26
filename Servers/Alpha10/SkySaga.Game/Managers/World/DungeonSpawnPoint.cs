using System.Linq;

namespace SkySaga.Game.Managers.World;

public sealed class DungeonSpawnPoint
{
    private const int PlaceAttempts = 12;

    private readonly IWorldManager _world;
    private readonly DungeonSpawner _spawner;
    private readonly DungeonSpawnRule _rule;
    private readonly List<string> _squad;
    private readonly Entity? _crystal;
    private readonly List<int> _alive = [];
    private int _spawned;
    private bool _isTriggered;
    private DateTime _nextUtc;

    public DungeonSpawnPoint(IWorldManager world, DungeonSpawner spawner)
    {
        _world = world;
        _spawner = spawner;
        _rule = EndGameTable.RuleOf(spawner);
        _squad = PickSquad(spawner.Squads);
        _crystal = spawner.Crystal is null ? null : FindCrystal(spawner.Crystal);
    }

    private Vector3 Centre => new(_spawner.At[0] + 0.5f, _spawner.At[1], _spawner.At[2] + 0.5f);

    private bool IsEndless => _rule.Total == 0;

    private bool IsCrystalBroken => _crystal is null || !_world.EntityManager.TryGetEntity(_crystal.Id, out _);

    public bool IsCleared => IsEndless ? _spawner.Crystal is null || IsCrystalBroken : _spawned >= _rule.Total && _alive.Count == 0;

    public bool IsCrystal(Entity entity) => _crystal?.Id == entity.Id;

    private static List<string> PickSquad(List<DungeonSquad> squads)
    {
        var roll = Random.Shared.NextDouble() * squads.Sum(squad => squad.Weight);

        return (squads.Find(squad => (roll -= squad.Weight) < 0) ?? squads[^1]).Members;
    }

    private Entity? FindCrystal(string name)
        => _world.EntityManager.Entities.Where(entity => entity.Name == name)
            .MinBy(entity => entity.TryGetComponent<TransformComponent>(out var transform) ? Vector3.Distance(transform.Position, Centre) : float.MaxValue);

    public void Tick(AiManager ai, IReadOnlyList<Vector3> players, DateTime now)
    {
        if (_alive.RemoveAll(IsGone) > 0)
            _nextUtc = now.AddSeconds(_rule.Delay[0] + Random.Shared.NextDouble() * (_rule.Delay[1] - _rule.Delay[0]));

        if (!_isTriggered)
            _isTriggered = _rule.PlayerRange <= 0 || players.Any(player => Vector3.Distance(player, Centre) <= _rule.PlayerRange);

        if (!_isTriggered || now < _nextUtc || _rule.AfterAllDead && _alive.Count > 0 || _spawner.Crystal is not null && IsCrystalBroken)
            return;

        var missing = _rule.AtOnce - _alive.Count;

        for (var left = IsEndless ? missing : Math.Min(missing, _rule.Total - _spawned); left > 0; left--)
            if (ai.Spawn(_squad[_spawned++ % _squad.Count], Place(), _spawner.Params) is { } creature)
                _alive.Add(creature.Id);
    }

    private bool IsGone(int id)
        => !_world.EntityManager.TryGetEntity(id, out var creature) || creature.TryGetComponent<ClientHealthComponent>(out var health) && health.IsDead;

    private Vector3 Place()
    {
        for (var attempt = 0; attempt < PlaceAttempts; attempt++)
        {
            var angle = Random.Shared.NextSingle() * MathF.Tau;
            var place = Centre + new Vector3(MathF.Sin(angle), 0f, MathF.Cos(angle)) * (Random.Shared.NextSingle() * _rule.Scatter);
            var voxel = new Vector3Int((int)MathF.Floor(place.X), (int)place.Y, (int)MathF.Floor(place.Z));

            if (_world.ChunkManager.GetVoxel(voxel) == WorldChunk.Air && _world.ChunkManager.GetVoxel(voxel + new Vector3Int(0, 1, 0)) == WorldChunk.Air
                && _world.ChunkManager.GetVoxel(voxel + new Vector3Int(0, -1, 0)) != WorldChunk.Air)
                return place;
        }

        return Centre;
    }
}
