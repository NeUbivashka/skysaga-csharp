using SkySaga.Game.Database;
namespace SkySaga.Game.Managers.World;

public interface IWorldManager
{
    WorldInfo Info { get; }
    WorldMatch? Match { get; }
    RaceTimers Races { get; }
    Landmarks Landmarks { get; }
    IslandPvP IslandPvP { get; }
    bool MayEdit(int entityId, Vector3Int voxel);
    System.Collections.Concurrent.ConcurrentDictionary<Vector3Int, float> VoxelDamage { get; }
    System.Collections.Concurrent.ConcurrentDictionary<Vector3Int, DateTime> VoxelRegeneration { get; }
    void HitVoxel(Vector3Int voxel, DateTime now);
    void RegenerateVoxels(DateTime now);
    IMapEntityManager EntityManager { get; }
    IMapChunkManager ChunkManager { get; }
    MapDefinition Definition { get; set; }

    (Vector3 Position, float YawDegrees) GetPlayerLandingPoint(Guid? character = null);
    (Vector3 Position, float YawDegrees) GetRespawnPoint(Guid? character);
    void SetCheckpoint(Guid character, Entity checkpoint);

    void SendInitialChunks(PlayerConnection connection);
    void SendInitialEntities(PlayerConnection connection, Entity player, PlayerInitializer playerInitializer);

    IEnumerable<Entity> InventoryFirst(IEnumerable<Entity> entities);
    List<Entity> SpawnCreature(string name, Vector3 position);

    Entity? SpawnTree(string typeName, Vector3Int root, int seed, bool fromMap, IReadOnlyList<string>? materials = null, int? length = null);
    bool IsUnderwater(Vector3 position);
    byte GetVoxelByTouchId(uint touchId);
    Vector3Int CellOfTouchId(uint touchId);
    float FallDamageScale(Vector3 position);
    void SendSea(PlayerConnection connection);
    bool IsDugEntity(int entityId);
    IReadOnlyList<WorldManager.MapArea> Areas { get; }
    Vector3? AreaPosition(string name);
    string? EditableEntityAt(Vector3Int voxel);
    void VoxelChanged(Vector3Int voxel);
    bool FirstAreaEntry(string name);
    IReadOnlyList<TreeDrop> CutTreeBlock(Vector3Int block);
    IEnumerable<TreeDrop> StandingTrees();
    bool CanUseDoor(Entity door, Guid? character);
    bool CanInteract(Entity entity, Guid? character);
    bool SetDoorOpen(Entity door, bool open, bool save = true);
    LogicNetwork Logic { get; }
    bool IsDoorCell(Vector3Int voxel);
    void DeviceInventoryChanged(Entity entity);
    bool IsOreVein(int entityId);
    bool HasOreVein(Vector3Int block);
    Entity? TakeOreVein(Vector3Int block);
    List<int> RemoveDevice(Entity entity, bool placedOnly, out WorldManager.PlacedDevice? placed);
    List<Entity> PlaceDevice(uint itemCrc, DeviceInfo device, Vector3Int voxel, Vector3 surfaceNormal, Vector3 hitPoint, float lookYawDegrees, Guid? owner, uint?[] materials, Guid? referenceId = null);
    List<Entity> RespawnMapCreature(Entity creature);
    (Vector3 Position, string? SpawnParams)? MapSpawnOf(int entityId);
    string TriggerEntitySpawner(string name, bool spawn);
    string TriggerMarkerSpawn(Entity marker);
    void Reset();

    void SaveLogic();

    void ShowPublishing(PublishedView? published);

    bool IsPublishedDevice(Entity entity);

    bool IsStock(Entity entity);

    bool IsProtectedDevice(Entity entity);

    IReadOnlyCollection<int> Projectors { get; }

    HashSet<Vector3Int> DeviceCells();

    bool IsAreaEmpty(IEnumerable<Vector3Int> cells);

    List<Entity> AddDevices(List<WorldManager.PlacedDevice> devices);

    List<DeviceFootprint> DeviceFootprints();

    int Revision { get; }
}
