using System.Linq;

namespace SkySaga.Game.Managers.World;

public sealed record Landmark(Entity Entity, string Name, string? Parent, Vector3 Min, Vector3 Max)
{
    public bool IsHitBy(Vector3 start, Vector3 ray)
    {
        var (enter, leave) = (0f, 1f);

        for (var axis = 0; axis < 3; axis++)
        {
            if (ray[axis] == 0f)
            {
                if (start[axis] < Min[axis] || start[axis] > Max[axis])
                    return false;

                continue;
            }

            var (a, b) = ((Min[axis] - start[axis]) / ray[axis], (Max[axis] - start[axis]) / ray[axis]);
            (enter, leave) = (Math.Max(enter, Math.Min(a, b)), Math.Min(leave, Math.Max(a, b)));
        }

        return enter <= leave;
    }

    public bool Contains(Vector3 position)
        => position.X >= Min.X && position.X <= Max.X && position.Y >= Min.Y && position.Y <= Max.Y && position.Z >= Min.Z && position.Z <= Max.Z;
}

public sealed class AdventureState
{
    public List<ActiveJobChallenge> Active { get; set; } = [];

    public List<string> Done { get; set; } = [];

    public Dictionary<string, List<string>> Vendors { get; } = new(StringComparer.OrdinalIgnoreCase);

    public bool Completed { get; set; }
}

public sealed class Landmarks
{
    public const string EntityName = "Landmark_FeatureGroup";

    private const float BelowFloor = 2f;

    private readonly List<Landmark> _all = [];
    private readonly Dictionary<int, string> _owners = [];
    private readonly Dictionary<int, string> _quests = [];

    public IReadOnlyList<Landmark> All => _all;

    public Dictionary<Guid, AdventureState> States { get; } = [];

    public QuestSupply? Supply { get; set; }

    public void Clear()
    {
        _all.Clear();
        _owners.Clear();
        _quests.Clear();
        Supply = null;
    }

    public void Spawned(Entity entity, WorldMapEntityData spec, Vector3 position)
    {
        if (spec.LandmarkOf is { } owner)
            _owners[entity.Id] = owner;

        if (spec.Quest is { } quest)
            _quests[entity.Id] = quest;

        if (spec.Landmark is not { } name || spec.Bounds is not [var halfX, var height, var halfZ]
            || !entity.TryGetComponent<ClientLandmarkComponent>(out var component))
            return;

        var (min, max) = (new Vector3(-halfX, -Math.Max(BelowFloor, spec.Below), -halfZ), new Vector3(halfX, height, halfZ));

        component.LandmarkName = name;
        component.LandmarkData = AdventureQuestTable.SharedLandmarkIndex(AdventureQuestTable.DisplayedAs(name));
        component.IsNested = spec.LandmarkParent is not null;
        component.LandmarkType = AdventureQuestTable.SharedLandmarkIndex(name) == 0 ? LandmarkType.Hidden
            : name.Contains("_Overground_", StringComparison.Ordinal) ? LandmarkType.Primary : LandmarkType.Secondary;

        if (entity.TryGetComponent<CustomBoundsComponent>(out var bounds))
            (bounds.BoundsMin, bounds.BoundsMax) = (min, max);

        _all.Add(new Landmark(entity, name, spec.LandmarkParent, position + min, position + max));
    }

    public void Link(IMapEntityManager entities)
    {
        foreach (var (id, owner) in _owners)
            if (entities.TryGetEntity(id, out var entity) && entity.TryGetComponent<ClientLandmarkLinkComponent>(out var link) && Find(owner) is { } landmark)
                link.LandmarkEntityId = landmark.Entity.Id;

        foreach (var landmark in _all)
            if (landmark.Parent is { } parent && Find(parent) is { } outer && landmark.Entity.TryGetComponent<ClientLandmarkLinkComponent>(out var link))
                link.LandmarkEntityId = outer.Entity.Id;
    }

    public void Respawned(Entity before, Entity after)
    {
        if (!_owners.Remove(before.Id, out var owner))
            return;

        _owners[after.Id] = owner;

        if (_quests.Remove(before.Id, out var quest))
            _quests[after.Id] = quest;

        if (after.TryGetComponent<ClientLandmarkLinkComponent>(out var link) && Find(owner) is { } landmark)
            link.LandmarkEntityId = landmark.Entity.Id;
    }

    public Landmark? Find(string name) => _all.Find(landmark => landmark.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    public string? OwnerOf(int entityId) => _owners.GetValueOrDefault(entityId);

    public string? QuestOf(int entityId) => _quests.GetValueOrDefault(entityId);

    public IEnumerable<int> EntitiesOf(string quest) => _quests.Where(entry => entry.Value.Equals(quest, StringComparison.OrdinalIgnoreCase)).Select(entry => entry.Key);

    public bool Belongs(string? landmark, string wanted, bool includeNested)
    {
        while (landmark is not null)
        {
            if (landmark.Equals(wanted, StringComparison.OrdinalIgnoreCase))
                return true;

            landmark = includeNested ? Find(landmark)?.Parent : null;
        }

        return false;
    }
}
