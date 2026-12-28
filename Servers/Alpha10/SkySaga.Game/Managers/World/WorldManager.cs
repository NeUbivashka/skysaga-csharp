using SkySaga.Data;
using SkySaga.Game.Database;
using System.Diagnostics.CodeAnalysis;
using System.Linq;

namespace SkySaga.Game.Managers.World;

public sealed class WorldManager : IWorldManager, IDisposable
{
    private readonly MapChunkManager _chunkManager;
    private readonly Random _random = new(1337);
    private FileSystemWatcher? _mapFileWatcher;
    private System.Threading.Timer? _reloadDebounceTimer;
    private volatile bool _reloadPending;

    public WorldInfo Info { get; }
    public IMapEntityManager EntityManager { get; }
    public IMapChunkManager ChunkManager => _chunkManager;
    public MapDefinition Definition { get; set; }
    public Entity? Airship { get; private set; }
    public LogicNetwork Logic { get; }

    public RaceTimers Races { get; }

    public IslandPvP IslandPvP { get; }

    public record StoredItem(uint ItemCrc, int Count, uint?[] Materials, uint? Durability = null, uint? TeachItem = null, Guid? IslandId = null, uint[]? Perks = null);

    public record PlacedDevice(uint ItemCrc, int X, int Y, int Z, Guid? Owner, uint?[] Materials, byte Face = 0, float Yaw = 0)
    {
        public List<StoredItem?> Items { get; set; } = [];

        public bool DoorOpen { get; set; }

        public Guid? ReferenceId { get; init; }

        public LogicNetwork.StoredNode Logic { get; set; } = new();
    }

    private readonly Dictionary<int, PlacedDevice> _deviceEntities = [];
    private readonly Dictionary<int, (uint ItemCrc, int X, int Y, int Z)> _islandMapDevices = [];
    private readonly Dictionary<Vector3Int, int> _oreVeins = [];
    private const byte OreVeinPart = 0;
    private const byte OreVeinFacing = 2;
    private const byte HoneyVoxel = 132;
    private const byte HexapusVoxel = 133;
    private const float SoftLandingScale = 0.5f;
    private const float GroundProbe = 0.1f;
    public const byte WaterVoxel = 50;

    private int? _seaLevel;
    private Entity? _sea;

    private readonly List<WorldMapEntityData> _mapTrees = [];
    private readonly List<(Entity Entity, string? Node, List<string> WiredFrom)> _mapNodes = [];

    private readonly Dictionary<int, List<Vector3Int>> _treeBlocks = [];
    private readonly Dictionary<Vector3Int, List<(int Entity, int Part)>> _coveredBlocks = [];
    private readonly Dictionary<int, (string Name, Dictionary<Vector3Int, LinkedVoxel> Cells)> _editableEntities = [];
    private readonly List<(Vector3Int Block, Data.Entities.OreVeinKind Kind, string Material)> _mapVeins = [];
    private readonly Dictionary<Vector3Int, string> _treeLoot = [];
    private readonly List<MapArea> _areas = [];

    public Landmarks Landmarks { get; } = new();
    private readonly HashSet<string> _enteredAreas = [];
    private static readonly Vector3 DefaultAreaHalf = new(3f, 4f, 3f);
    private const string TriggerPrefix = "OldCity_Trigger_";
    private static readonly string[] AreaEntities = ["PickupEntitySpawner"];

    private readonly List<PlacedDevice> _devices = [];
    private readonly HashSet<int> _stock = [];
    private int _devicesRevision;

    private HashSet<Vector3Int> _doorCells = [];
    private HashSet<Vector3Int> _doorVoxels = [];

    private const int CheckpointSearchRadius = 4;
    private const int CheckpointClearance = 2;

    private readonly Dictionary<Guid, float[]> _checkpoints;
    private readonly object _devicesLock = new();

    private readonly Dictionary<int, (Vector3 Position, float? Yaw, string? SpawnParams)> _mapCreatureSpawns = [];

    private readonly PlayerConnectionManager _playerConnectionManager;

    private (Vector3 Position, float Yaw)? _playerStart;

    private readonly Dictionary<string, (Vector3 Position, float Yaw)> _spawners = new(StringComparer.OrdinalIgnoreCase);

    private readonly Dictionary<string, List<int>> _spawnedBySpawner = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<int, List<string>> _markerSpawns = [];

    private const int LandingSearchRadius = 16;

    public System.Collections.Concurrent.ConcurrentDictionary<Vector3Int, float> VoxelDamage { get; } = new();
    public System.Collections.Concurrent.ConcurrentDictionary<Vector3Int, DateTime> VoxelRegeneration { get; } = new();

    private const float VoxelRegenerationPerSecond = 5f;
    private static readonly TimeSpan VoxelRegenerationDelay = TimeSpan.FromSeconds(1);
    private static readonly TimeSpan VoxelRegenerationInterval = TimeSpan.FromSeconds(1);
    private DateTime _nextVoxelRegeneration;

    public WorldManager(WorldInfo info, PlayerConnectionManager playerConnectionManager)
    {
        ArgumentNullException.ThrowIfNull(playerConnectionManager);

        Info = info;
        _playerConnectionManager = playerConnectionManager;
        EntityManager = new EntityManager();
        _chunkManager = new MapChunkManager(info, playerConnectionManager);
        Logic = new LogicNetwork(this, playerConnectionManager);
        Races = new RaceTimers(this, playerConnectionManager);
        IslandPvP = new IslandPvP(this);
        _checkpoints = info.IsPersistent ? WorldStore.LoadCheckpoints(info.Id) : [];

        InitializeWorld();
        SetupMapFileWatcher();
    }

    private void SetupMapFileWatcher()
    {
        if (Info.TemplateVersion is not null)
            return;

        try
        {
            string fullPath = TemplateStore.FilePath(Info.Template);
            string? dir = Path.GetDirectoryName(fullPath);
            if (string.IsNullOrEmpty(dir))
                return;

            Directory.CreateDirectory(dir);

            _mapFileWatcher = new FileSystemWatcher(dir)
            {
                Filter = Path.GetFileName(fullPath) + "*",
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.FileName,
                EnableRaisingEvents = true
            };

            _mapFileWatcher.Changed += OnMapFileChanged;
            _mapFileWatcher.Created += OnMapFileChanged;
            _mapFileWatcher.Renamed += OnMapFileChanged;

            Console.WriteLine($"[WorldManager] {Info.Kind} {Info.Id} watches {fullPath}: saving the template reloads this world.");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[WorldManager] Could not set up map file watcher (auto-reload disabled): {ex.Message}");
        }
    }

    private void OnMapFileChanged(object sender, FileSystemEventArgs e)
    {
        _reloadDebounceTimer?.Dispose();
        _reloadDebounceTimer = new System.Threading.Timer(_ => _reloadPending = true, null, 400, System.Threading.Timeout.Infinite);
    }

    public void ReloadChangedTemplate()
    {
        if (!_reloadPending)
            return;

        _reloadPending = false;
        Console.WriteLine($"[WorldManager] {Info.Template} changed on disk - reloading {Info.Kind} {Info.Id}...");

        try
        {
            Reset();
            Console.WriteLine("[WorldManager] Map auto-reload complete.");
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[WorldManager] Map auto-reload failed: {ex.Message}");
        }
    }

    public void Dispose()
    {
        _mapFileWatcher?.Dispose();
        _reloadDebounceTimer?.Dispose();
    }

    [MemberNotNull(nameof(Definition))]
    private void InitializeWorld()
    {
        const bool meandrosEnabled = false;
        if (meandrosEnabled && MeandrosSceneLoader.TryLoad(ChunkManager, out var meandrosDefinition, out var meandrosEntities) && meandrosDefinition is not null)
        {
            Definition = meandrosDefinition;

            SpawnEntitiesFromMap(meandrosEntities, out var meandrosAirship);

            SpawnAirship(meandrosAirship);
            ChunkManager.LoadSavedEdits();
            PlaceLinkedVoxels(Airship);

            return;
        }

        VoxelDamage.Clear();
        VoxelRegeneration.Clear();
        _seaLevel = null;
        _sea = null;

        if (WorldMapLoader.TryLoad(ChunkManager, Info, VoxelDamage, out var loadedDefinition, out var loadedEntities) && loadedDefinition is not null)
        {
            Definition = loadedDefinition;

            SpawnEntitiesFromMap(loadedEntities, out var mapAirship);

            if (Info.Kind == Data.Entities.WorldKind.Ftue && _playerStart is null && _spawners.TryGetValue(FtueEvaSpawner, out var eva))
                _playerStart = (eva.Position - new Vector3(MathF.Sin(eva.Yaw * MathF.PI / 180f), 0f, MathF.Cos(eva.Yaw * MathF.PI / 180f)) * FtueStartBehindEva, eva.Yaw);

            if (mapAirship is not null || _playerStart is null)
                SpawnAirship(mapAirship);
            else
                Console.WriteLine($"[WorldManager] The map has a Player start and no Airship: players start at {_playerStart.Value.Position}.");
        }
        else
        {
            Console.WriteLine($"[WorldManager] The template {Info.Template} could not be loaded - starting an empty world.");

            Definition = new MapDefinition
            {
                MapSizeChunks = new Vector3Int(4, 4, 4),

                Spec = MapSpec.Ftue(seed: 1337),
                GameMode = (uint)Info.GameMode,
                AdventureType = "Adventure",

                MapFileName = "TestMap"
            };

            SpawnAirship(null);
        }

        if (Info.Kind == Data.Entities.WorldKind.Island && !Info.IsCopy)
        {
            WorldStore.EnsureCaveDisplay(Info.Id);
            WorldStore.EnsureMailbox(Info.Id);
        }

        ChunkManager.LoadSavedEdits();

        foreach (var voxel in VoxelDamage.Keys)
            if (ChunkManager.HasEdit(voxel))
                VoxelDamage.TryRemove(voxel, out _);

        LoadDevices();
        Logic.WireMap(_mapNodes);
        LoadOreVeins();

        foreach (var tree in _mapTrees)
            SpawnTree(tree.TreeType!, new Vector3Int(tree.X, tree.Y, tree.Z), tree.Seed ?? 0, fromMap: true, tree.Materials, tree.Length);

        foreach (var entity in EntityManager.Entities.ToList())
            PlaceLinkedVoxels(entity);

        RefreshDevices();
        SpawnTimeOfDay();
        SpawnWorldComposition();
        SpawnIslandCustomisation();
        Races.Spawn();
        BlueprintStudios.Prepare(this);
        Match = WorldMatch.Create(this);
    }

    public WorldMatch? Match { get; private set; }

    public bool MayEdit(int entityId, Vector3Int voxel) => BlueprintStudios.MayEdit(this, voxel) && Match?.MayEdit(entityId, voxel) != false
        && (_editableEntities.Count == 0 || _editableEntities.Values.Any(entity => entity.Cells.ContainsKey(voxel)));

    private void SpawnAirship((Vector3 Position, float Yaw)? place)
    {
        var position = place?.Position
            ?? SpawnFinder.FindEdgeSpawnPoint(ChunkManager, Definition.MapSizeChunks, _random)
            ?? SpawnFinder.FindSafeSpawnPoint(ChunkManager, Definition.MapSizeChunks);

        if (!EntityManager.TryCreateEntity("Airship", out var airShip))
            return;

        Airship = airShip;

        if (airShip.TryGetComponent<TransformComponent>(out var transformComponent))
            (transformComponent.Position, transformComponent.YawDegrees) = (position, place?.Yaw ?? 0f);

        if (airShip.TryGetComponent<ClientPickupComponent>(out var pickup))
        {
            var nameHash = Util.ComputeCrc32("Airship");

            pickup.InventoryItemSpec = new InventoryItemRef
            {
                Kind = (ushort)ItemTable.IndexOf(nameHash),
                Amounts = MaterialTable.TryGet(nameHash, out var materials) ? [.. materials] : []
            };
        }
    }

    private void SpawnWorldComposition()
    {
        if (EntityManager.TryCreateEntity("WorldComposition", out var worldComposition) &&
            worldComposition.TryGetComponent<ClientWorldCompositionComponent>(out var composition))
        {
            composition.PaletteCrc =
                uint.TryParse(Environment.GetEnvironmentVariable("SKYSAGA_PALETTE"), out var palette)
                    ? palette : Definition.Spec.Palette;
            composition.TerrainType = MapSettings.TerrainTypeOf(Definition.Spec);
            composition.MinWalkableYPosition = 0;

            if (worldComposition.TryGetComponent<ClientAdventureQuestsComponent>(out var quests))
                quests.PrimaryQuestData = AdventureQuests.PrimaryQuest(this);
        }
    }

    private Entity? _islandCustomisation;

    private void SpawnIslandCustomisation()
    {
        _islandCustomisation = null;

        if (!Info.IsIsland || !EntityManager.TryCreateEntity("HomeIslandCustomisation", out var customisation))
            return;

        _islandCustomisation = customisation;
        ShowPublishing(PublishStore.Load(Info.PublicId));
        ShowPvPLeaderboard();
    }

    private void ShowPvPLeaderboard()
    {
        if (_islandCustomisation is null || !_islandCustomisation.TryGetComponent<ClientHomeIslandCustomisationComponent>(out var customisation)
            || customisation.PvpLeaderboardUuid is not null)
            return;

        if (IslandPvP.IsActive || EntityManager.Entities.Any(IsPvPLeaderboard))
            customisation.PvpLeaderboardUuid = IslandPvP.Board;
    }

    private static readonly uint PvPLeaderboardDisplay = Util.ComputeCrc32("UserPvP");

    private static bool IsPvPLeaderboard(Entity entity)
        => entity.TryGetComponent<LeaderboardComponent>(out var leaderboard) && leaderboard.LeaderboardDisplay == PvPLeaderboardDisplay;

    public void ShowPublishing(PublishedView? published)
    {
        if (_islandCustomisation is null || !_islandCustomisation.TryGetComponent<ClientHomeIslandCustomisationComponent>(out var customisation))
            return;

        customisation.Singleton = !Info.IsCopy;
        customisation.Show(published?.Settings ?? PublishSettings.Empty, Info.IsCopy || published?.CopyId is not null);
    }

    public bool IsPublishedDevice(Entity entity) => Info.IsCopy && (_deviceEntities.ContainsKey(entity.Id) || _islandMapDevices.ContainsKey(entity.Id));

    public bool IsStock(Entity entity) => _stock.Contains(entity.Id);

    public int Revision => ChunkManager.Revision + _devicesRevision;

    public bool IsProtectedDevice(Entity entity)
    {
        lock (_devicesLock)
            return IsPublishedDevice(entity) || LootChests.IsLootChest(entity) || Info.IsStudio && !_deviceEntities.ContainsKey(entity.Id)
                || Info.IsMatch && !_deviceEntities.ContainsKey(entity.Id) && !entity.TryGetComponent<ClientEnemyAiComponent>(out _) && Match?.MayDestroy(entity) != true;
    }

    public List<DeviceFootprint> DeviceFootprints()
    {
        lock (_devicesLock)
            return [.. _deviceEntities.Select(entry => EntityManager.TryGetEntity(entry.Key, out var entity) && entity.TryGetComponent<TransformComponent>(out var transform)
                    ? FootprintOf(entry.Value, entity, transform) : null)
                .OfType<DeviceFootprint>()];
    }

    private static DeviceFootprint FootprintOf(PlacedDevice placed, Entity entity, TransformComponent transform)
    {
        var cell = ClientVoxelLinkComponent.WorldCell(transform.Position, transform.YawDegrees, new Vector3Int(0, 0, 0));
        HashSet<Vector3Int> cells = [cell];

        var mount = DeviceTable.MountOf(entity.Name);

        if (!mount.OnWall && entity.TryGetComponent<ClientVoxelLinkComponent>(out var voxelLink))
            cells.UnionWith(voxelLink.Voxels.Where(voxel => voxel.Offset.Y >= mount.Bottom && voxel.Offset.Y < mount.Top)
                .Select(voxel => ClientVoxelLinkComponent.WorldCell(transform.Position, transform.YawDegrees, voxel.Offset)));

        return new DeviceFootprint(placed, transform.Position, transform.YawDegrees, entity.TryGetComponent<ClientDynamicPlaceAgainstWallComponent>(out _), cell, cells);
    }


    private void SpawnTimeOfDay()
    {
        if (EntityManager.TryCreateEntity("TimeOfDay", out var timeOfDay) &&
            timeOfDay.TryGetComponent<ClientTimeOfDayComponent>(out var clientTimeOfDayComponent))
        {
            var clock = DayClock.For(Info.Kind, Definition.Spec);

            clientTimeOfDayComponent.StartTimeOfDay =
                int.TryParse(Environment.GetEnvironmentVariable("SKYSAGA_TIME_OF_DAY"), out var tod) ? tod
                    : (int)Math.Round(clock.Hours / 24 * TimeOfDayComponent.DayLength);
            clientTimeOfDayComponent.FixedTimeOfDay = clock.IsFixed || Environment.GetEnvironmentVariable("SKYSAGA_TIME_FROZEN") == "1";
            clientTimeOfDayComponent.DayNightCycleDuration = (int)Math.Round(clock.CycleMinutes * 64);
            clientTimeOfDayComponent.RealWorldStartTime = RakNet.RakNet.GetTime();
            clientTimeOfDayComponent.TimeStretch = TimeOfDayComponent.NormalStretch;

            clientTimeOfDayComponent.TimeOfDayOffset = clientTimeOfDayComponent.StartTimeOfDay;
        }
    }

    private void PlaceLinkedVoxels(Entity? entity)
    {
        if (entity is null
            || !entity.TryGetComponent<ClientVoxelLinkComponent>(out var voxelLink)
            || !entity.TryGetComponent<TransformComponent>(out var transform))
            return;

        foreach (var (position, voxelType) in voxelLink.GetWorldVoxels(transform.Position, transform.YawDegrees))
        {
            var chunkPosition = new Vector3Int(FloorDiv(position.X, ChunkSize), FloorDiv(position.Y, ChunkSize), FloorDiv(position.Z, ChunkSize));
            var localPosition = new Vector3Int(position.X - chunkPosition.X * ChunkSize, position.Y - chunkPosition.Y * ChunkSize, position.Z - chunkPosition.Z * ChunkSize);
            var chunk = ChunkManager.GetOrCreateChunk(chunkPosition);

            if (chunk.GetVoxel(localPosition) == WorldChunk.Air)
                chunk.SetVoxel(localPosition, voxelType);
        }

        Console.WriteLine($"[WorldManager] Placed {voxelLink.Voxels.Count} linked voxels of {entity.Name}#{entity.Id}.");
    }

    public bool CanPlaceDevice(DeviceInfo device, Vector3Int anchor, float yawDegrees = 0, Vector3Int? wall = null)
    {
        var origin = DeviceTable.Origin(device, anchor, yawDegrees);
        var mount = DeviceTable.MountOf(device.Entity);
        var taken = DeviceCells();

        if (taken.Contains(ClientVoxelLinkComponent.WorldCell(origin, yawDegrees, new Vector3Int(0, 0, 0))))
            return false;

        if (Info.IsStudio && device.Cells.Append(new Vector3Int(0, 0, 0)).Any(cell => (mount.OnWall || cell.Y >= mount.Bottom && cell.Y < mount.Top)
                && !BlueprintGeometry.IsBuildable(ClientVoxelLinkComponent.WorldCell(origin, yawDegrees, cell))))
            return false;

        if (Match is { } match && device.Cells.Append(new Vector3Int(0, 0, 0)).Any(cell => (mount.OnWall || cell.Y >= mount.Bottom && cell.Y < mount.Top)
                && !match.IsBuildable(ClientVoxelLinkComponent.WorldCell(origin, yawDegrees, cell))))
            return false;

        if (wall is { } support && mount.OnWall)
            return ChunkManager.GetVoxel(anchor) == WorldChunk.Air && ChunkManager.GetVoxel(support) != WorldChunk.Air;

        foreach (var cell in device.Cells)
        {
            var position = ClientVoxelLinkComponent.WorldCell(origin, yawDegrees, cell);
            var isAir = ChunkManager.GetVoxel(position) == WorldChunk.Air;

            var isSupport = mount.OnWall || cell.Y < mount.Bottom || cell.Y >= mount.Top;

            if (isSupport ? isAir : !isAir || taken.Contains(position))
                return false;
        }

        return true;
    }

    public HashSet<Vector3Int> DeviceCells()
    {
        var cells = new HashSet<Vector3Int>();

        foreach (var entity in EntityManager.Entities.ToList())
        {
            if (!DeviceTable.TryGetByEntity(entity.Name, out _) || !entity.TryGetComponent<TransformComponent>(out var transform))
                continue;

            cells.Add(ClientVoxelLinkComponent.WorldCell(transform.Position, transform.YawDegrees, new Vector3Int(0, 0, 0)));

            if (entity.TryGetComponent<ClientVoxelLinkComponent>(out var voxelLink))
                foreach (var (position, _) in voxelLink.GetWorldVoxels(transform.Position, transform.YawDegrees))
                    cells.Add(position);
        }

        cells.UnionWith(_doorCells);
        return cells;
    }

    private static List<Vector3Int> LeafCellsOf(Entity door, bool open)
        => DeviceTable.TryGetByEntity(door.Name, out var device)
            && door.TryGetComponent<ClientDoorComponent>(out var component)
            && door.TryGetComponent<TransformComponent>(out var transform)
            ? [.. DoorLeaf.Cells(device, component.DoorType, open)
                .Select(cell => ClientVoxelLinkComponent.WorldCell(transform.Position, transform.YawDegrees, cell))]
            : [];

    private void RefreshDevices()
    {
        RefreshDoorCells();
        JoinedModels.Refresh(EntityManager.Entities, SetYaw);
    }

    private void RefreshDoorCells()
    {
        var doors = EntityManager.Entities
            .Select(entity => (Entity: entity, Door: entity.TryGetComponent<ClientDoorComponent>(out var door) ? door : null))
            .Where(entry => entry.Door is not null)
            .Select(entry => (Closed: LeafCellsOf(entry.Entity, false), Leaf: LeafCellsOf(entry.Entity, entry.Door!.DoorOpen)))
            .ToList();

        var leaves = doors.SelectMany(door => door.Leaf).ToHashSet();

        foreach (var cell in _doorVoxels.Except(leaves).ToList())
        {
            _doorVoxels.Remove(cell);

            if (ChunkManager.GetVoxel(cell) == DoorLeaf.EntityVoxel)
                ChunkManager.SetVoxelUnsaved(cell, WorldChunk.Air);
        }

        foreach (var cell in leaves.Where(cell => ChunkManager.GetVoxel(cell) == WorldChunk.Air))
        {
            ChunkManager.SetVoxelUnsaved(cell, DoorLeaf.EntityVoxel);
            _doorVoxels.Add(cell);
        }

        _doorCells = [.. doors.SelectMany(door => door.Closed), .. leaves];
    }

    public bool IsDoorCell(Vector3Int voxel) => _doorCells.Contains(voxel);

    public bool CanUseDoor(Entity door, Guid? character)
        => door.TryGetComponent<ClientDoorComponent>(out _) && CanInteract(door, character);

    public bool CanInteract(Entity entity, Guid? character)
        => entity.TryGetComponent<ClientInteractionComponent>(out var interaction)
            && interaction is { Enabled: true, Sealed: false, ArbitrarilySealed: false }
            && (!interaction.OwnerOnly || entity.TryGetComponent<ClientOwnerComponent>(out var owner) && owner.Owner is not null && owner.Owner == character)
            && !(interaction.LogicConnectionPreventsManualInteraction && Logic.IsDriven(entity));

    public bool SetDoorOpen(Entity door, bool open, bool save = true)
    {
        if (!door.TryGetComponent<ClientDoorComponent>(out var component) || component.DoorOpen == open)
            return false;

        if (LeafCellsOf(door, open).Except(LeafCellsOf(door, !open)).Any(cell => ChunkManager.GetVoxel(cell) != WorldChunk.Air))
            return false;

        component.DoorOpen = open;
        RefreshDoorCells();

        lock (_devicesLock)
        {
            if (_deviceEntities.TryGetValue(door.Id, out var placed))
            {
                placed.DoorOpen = open;

                if (save)
                    SaveDevices();
            }
        }

        return true;
    }

    private static Vector3Int SnapEvenAxes(DeviceInfo device, Vector3Int anchor, Vector3 hitPoint, float yawDegrees)
    {
        var (evenX, evenZ) = ((device.MaxX - device.MinX) % 2 == 1, (device.MaxZ - device.MinZ) % 2 == 1);

        if (((int)MathF.Round(yawDegrees / 90f) % 2 + 2) % 2 == 1)
            (evenX, evenZ) = (evenZ, evenX);

        return new Vector3Int(evenX ? (int)MathF.Round(hitPoint.X) : anchor.X, anchor.Y, evenZ ? (int)MathF.Round(hitPoint.Z) : anchor.Z);
    }

    private static Vector3Int AnchorFor(DeviceTable.DeviceMount mount, Vector3Int placeAt, byte face, bool againstWall)
    {
        if (againstWall)
            return placeAt;

        if (mount.OnWall && face is not (2 or 3))
            return new Vector3Int(placeAt.X, placeAt.Y + (int)MathF.Floor((1 - mount.Bottom - mount.Top) / 2f), placeAt.Z);

        return face == 3
            ? new Vector3Int(placeAt.X, placeAt.Y + 1 - mount.Top, placeAt.Z)
            : new Vector3Int(placeAt.X, placeAt.Y - mount.Bottom, placeAt.Z);
    }

    private bool PlacesAgainstWall(string entityName)
    {
        if (!EntityManager.TryCreateEntity(entityName, out var entity))
            return false;

        var againstWall = entity.TryGetComponent<ClientDynamicPlaceAgainstWallComponent>(out _);

        EntityManager.RemoveEntity(entity.Id);

        return againstWall;
    }

    private static float FacingPlayer(float lookYawDegrees)
    {
        var yaw = MathF.Round((lookYawDegrees + 180f) / 90f) * 90f % 360f;

        return yaw > 180f ? yaw - 360f : yaw <= -180f ? yaw + 360f : yaw;
    }

    public List<Entity> PlaceDevice(uint itemCrc, DeviceInfo device, Vector3Int voxel, Vector3 surfaceNormal, Vector3 hitPoint, float lookYawDegrees, Guid? owner, uint?[] materials, Guid? referenceId = null)
    {
        var face = ClientDynamicPlaceAgainstWallComponent.FaceOf(surfaceNormal);
        var againstWall = PlacesAgainstWall(device.Entity);
        var mount = DeviceTable.MountOf(device.Entity);
        var fromNormal = MathF.Round(MathF.Atan2(surfaceNormal.X, surfaceNormal.Z) * 180f / MathF.PI / 90f) * 90f;
        var yaw = againstWall
            ? face is 2 or 3 ? 0f : MathF.Atan2(surfaceNormal.X, surfaceNormal.Z) * 180f / MathF.PI
            : mount.OnWall && face is not (2 or 3) ? fromNormal : FacingPlayer(lookYawDegrees);
        var anchor = againstWall ? voxel : SnapEvenAxes(device, AnchorFor(mount, voxel, face, againstWall), hitPoint, yaw);

        var wall = new Vector3Int(
            anchor.X - (int)MathF.Round(surfaceNormal.X),
            anchor.Y - (int)MathF.Round(surfaceNormal.Y),
            anchor.Z - (int)MathF.Round(surfaceNormal.Z));

        if (!CanPlaceDevice(device, anchor, againstWall ? 0f : yaw, againstWall ? wall : null))
            return [];

        var placed = new PlacedDevice(itemCrc, anchor.X, anchor.Y, anchor.Z, owner, materials, face, yaw) { ReferenceId = referenceId };

        return AddDevices([placed]);
    }

    public bool IsAreaEmpty(IEnumerable<Vector3Int> cells)
    {
        var taken = DeviceCells();
        var size = Definition.MapSizeChunks;

        return cells.All(cell => cell.X >= 0 && cell.Y >= 0 && cell.Z >= 0
            && cell.X < size.X * ChunkSize && cell.Y < size.Y * ChunkSize && cell.Z < size.Z * ChunkSize
            && ChunkManager.GetVoxel(cell) == WorldChunk.Air && !taken.Contains(cell));
    }

    public List<Entity> AddDevices(List<PlacedDevice> devices)
    {
        List<Entity> all = [];
        List<PlacedDevice> added = [];

        foreach (var placed in devices)
        {
            if (!DeviceTable.TryGet(placed.ItemCrc, out var device) || SpawnDevice(placed, device) is not { Count: > 0 } entities)
                continue;

            PlaceDeviceVoxels(entities[^1]);
            all.AddRange(entities);
            added.Add(placed);
        }

        if (added.Count == 0)
            return all;

        lock (_devicesLock)
        {
            _devices.AddRange(added);
            SaveDevices();
        }

        RefreshDevices();
        return all;
    }

    private void PlaceDeviceVoxels(Entity entity)
    {
        foreach (var (position, voxelType) in LinkedVoxelsOf(entity))
            if (ChunkManager.GetVoxel(position) == WorldChunk.Air)
                ChunkManager.SetVoxelUnsaved(position, voxelType);
    }

    private void ClearDeviceVoxels(Entity entity)
    {
        foreach (var (position, voxelType) in LinkedVoxelsOf(entity))
            if (ChunkManager.GetVoxel(position) == voxelType)
                ChunkManager.SetVoxelUnsaved(position, WorldChunk.Air);
    }

    private static IEnumerable<(Vector3Int Position, byte VoxelType)> LinkedVoxelsOf(Entity entity)
        => entity.TryGetComponent<ClientVoxelLinkComponent>(out var voxelLink) && entity.TryGetComponent<TransformComponent>(out var transform)
            ? voxelLink.GetWorldVoxels(transform.Position, transform.YawDegrees)
            : [];

    private readonly HashSet<int> _projectors = [];

    public IReadOnlyCollection<int> Projectors => _projectors;

    private void SpawnProjectorArea(List<Entity> entities, PlacedDevice placed)
    {
        var projector = entities[^1];

        if (!projector.TryGetComponent<ClientBlueprintConstructorComponent>(out var constructor))
            return;

        if (projector.TryGetComponent<BlueprintDataStoreComponent>(out var store))
            store.Project = BlueprintProject.Load(placed.ReferenceId);

        if (!EntityManager.TryCreateEntity(BlueprintRules.Data.ProjectorArea, out var area))
            return;

        if (projector.TryGetComponent<TransformComponent>(out var from) && area.TryGetComponent<TransformComponent>(out var to))
        {
            to.Position = from.Position;
            to.YawDegrees = from.YawDegrees;
        }

        constructor.BlueprintAreaEntity = area.Id;
        entities.Insert(0, area);
        _projectors.Add(projector.Id);
    }

    public List<int> RemoveDevice(Entity entity, bool placedOnly, out PlacedDevice? placed)
    {
        placed = null;

        if (!DeviceTable.TryGetByEntity(entity.Name, out _))
            return [];

        lock (_devicesLock)
        {
            if (placedOnly && !_deviceEntities.ContainsKey(entity.Id) && !_islandMapDevices.ContainsKey(entity.Id))
                return [];
        }

        Logic.Remove(entity.Id);

        ClearDeviceVoxels(entity);

        List<int> removed = entity.TryGetComponent<ClientInventoryComponent>(out var inventory)
            ? [.. inventory.InventoryEntityList.Where(id => id != 0)]
            : [];

        if (_projectors.Remove(entity.Id) && entity.TryGetComponent<ClientBlueprintConstructorComponent>(out var constructor))
            removed.Add(constructor.BlueprintAreaEntity);

        foreach (var id in removed)
            EntityManager.RemoveEntity(id);

        lock (_devicesLock)
        {
            if (_deviceEntities.Remove(entity.Id, out var found))
            {
                placed = found;
                _devices.RemoveAll(device => ReferenceEquals(device, found));
                SaveDevices();
            }
        }

        if (placed is null && Info.IsAdventure && entity.TryGetComponent<TransformComponent>(out var origin))
            placed = new PlacedDevice(Util.ComputeCrc32(entity.Name), (int)MathF.Floor(origin.Position.X), (int)MathF.Floor(origin.Position.Y),
                (int)MathF.Floor(origin.Position.Z), null, [.. ResourcePickups.MaterialsOf(entity)]);

        if (_islandMapDevices.Remove(entity.Id, out var mapCell))
        {
            WorldStore.AddRemovedMapDevice(Info.Id, mapCell.ItemCrc, mapCell.X, mapCell.Y, mapCell.Z);
            placed = new PlacedDevice(mapCell.ItemCrc, mapCell.X, mapCell.Y, mapCell.Z, Info.OwnerCharacterId, [.. ResourcePickups.MaterialsOf(entity)]);
        }

        EntityManager.RemoveEntity(entity.Id);
        RefreshDevices();
        removed.Add(entity.Id);
        return removed;
    }

    public void DeviceInventoryChanged(Entity entity)
    {
        lock (_devicesLock)
        {
            if (!_deviceEntities.TryGetValue(entity.Id, out var placed)
                || !entity.TryGetComponent<ClientInventoryComponent>(out var inventory))
                return;

            placed.Items = [.. inventory.InventoryEntityList.Select(id =>
                id != 0 && EntityManager.TryGetEntity(id, out var item)
                    && item.TryGetComponent<InventoryItemComponent>(out var component)
                    && component.InventorySlotData.Name is uint crc
                    ? new StoredItem(crc, component.InventorySlotData.Count, ResourcePickups.MaterialsOf(item), ItemWear.DurabilityOf(item), component.TeachItemCrc, IslandPromoters.IslandOf(item), ItemPerks.Of(item))
                    : null)];

            SaveDevices();
        }
    }

    private List<Entity> SpawnDevice(PlacedDevice placed, DeviceInfo device)
    {
        var entities = SpawnCreature(device.Entity, DeviceTable.Origin(device, new Vector3Int(placed.X, placed.Y, placed.Z)));

        if (entities.Count == 0)
            return entities;

        if (entities[^1].TryGetComponent<ClientOwnerComponent>(out var owner))
            owner.Owner = placed.Owner;

        if (entities[^1].TryGetComponent<ClientDynamicPlaceAgainstWallComponent>(out var placement))
        {
            var rule = WallPlacementTable.ForFace(placement.PlacementData ?? device.Entity, placed.Face);

            placement.PlacedOnFace = placed.Face;
            SetYaw(entities[^1], placed.Yaw + rule.Yaw);

            if (entities[^1].TryGetComponent<TransformComponent>(out var transform))
                transform.PitchDegrees = rule.Pitch;
        }
        else if (placed.Yaw != 0)
        {
            SetYaw(entities[^1], placed.Yaw);

            if (entities[^1].TryGetComponent<TransformComponent>(out var turned))
                turned.Position = DeviceTable.Origin(device, new Vector3Int(placed.X, placed.Y, placed.Z), placed.Yaw);
        }

        SetDeviceItemSpec(entities[^1], placed.ItemCrc, placed.Materials);
        FillLinkedVoxels(entities[^1], device);
        _deviceEntities[entities[^1].Id] = placed;

        if (entities[^1].TryGetComponent<ClientDoorComponent>(out var door))
            door.DoorOpen = placed.DoorOpen;

        Logic.Register(entities[^1], placed.Logic);
        SpawnProjectorArea(entities, placed);

        if (IsPvPLeaderboard(entities[^1]))
            ShowPvPLeaderboard();

        if (entities[^1].TryGetComponent<ClientInventoryComponent>(out var inventory) && inventory.MaxInventorySlots > 0)
        {
            var slots = inventory.SlotTotal;
            var items = placed.Items
                .Select(stored => stored is null ? 0
                    : PlayerInitializer.CreateInventoryItem(EntityManager, stored.ItemCrc, stored.Count, materialOverrides: stored.Materials, durability: stored.Durability, teachItem: stored.TeachItem, islandId: stored.IslandId, perks: stored.Perks)?.Id ?? 0)
                .Take(slots)
                .ToList();

            inventory.InventoryEntityList = [.. items, .. Enumerable.Repeat(0, Math.Max(0, slots - items.Count))];
        }

        return entities;
    }

    private static void FillLinkedVoxels(Entity entity, DeviceInfo device)
    {
        if (entity.TryGetComponent<ClientVoxelLinkComponent>(out var voxelLink)
            && voxelLink.Voxels.Count == 0
            && voxelLink.VoxelType is byte voxelType)
            voxelLink.Voxels = [.. device.Cells.Select(cell => new LinkedVoxel(cell, voxelType))];
    }

    private static void SetDeviceItemSpec(Entity entity, uint itemCrc, uint?[] materials)
    {
        if (entity.TryGetComponent<ClientPerUserInventoryStoreComponent>(out var store))
            store.IsLootFountain = false;

        SetItemSpec(entity, itemCrc, materials);
    }

    private static void SetItemSpec(Entity entity, uint itemCrc, uint?[] materials)
    {
        if (entity.TryGetComponent<ClientPickupComponent>(out var pickup))
            pickup.InventoryItemSpec = new InventoryItemRef
            {
                Kind = (ushort)ItemTable.IndexOf(itemCrc),
                Amounts = [.. materials]
            };
    }

    private void LoadDevices()
    {
        lock (_devicesLock)
        {
            _devices.Clear();
            _deviceEntities.Clear();

            if (Info.HasSavedState)
                _devices.AddRange(WorldStore.LoadDevices(Info.Id).Select(FromRecord));

            Logic.Reset(_devices.Select(placed => placed.Logic));

            foreach (var placed in _devices)
                if (DeviceTable.TryGet(placed.ItemCrc, out var device))
                    SpawnDevice(placed, device);

            Logic.RestoreWires();

            Console.WriteLine($"[WorldManager] Loaded {_devices.Count} placed devices.");
        }
    }

    private void LoadOreVeins()
    {
        _oreVeins.Clear();

        if (Info.Kind == Data.Entities.WorldKind.Island && !Info.IsCopy)
            WorldStore.EnsureOreVeins(Info.Id);

        RestoreOreVeins();

        foreach (var (block, kind, name) in _mapVeins)
            if (VeinMaterial(name) is { } material)
                SpawnOreVein(new Data.Entities.OreVein { X = block.X, Y = block.Y, Z = block.Z, Kind = kind, Material = material });

        Console.WriteLine($"[WorldManager] Loaded {_oreVeins.Count} ore veins.");
    }

    private uint? VeinMaterial(string metal)
        => MapSettings.PaletteVoxel(Definition.Spec, metal) is { } voxel ? BlockCrcMapping.GetMaterial(voxel)
            : TerrainGenerator.IsMetalSlot(metal) ? null : Util.ComputeCrc32(metal);

    public void RestoreOreVeins()
    {
        if (Info.Kind != Data.Entities.WorldKind.Island)
            return;

        foreach (var vein in WorldStore.LoadOreVeins(Info.Id))
            if (!_oreVeins.ContainsKey(new Vector3Int(vein.X, vein.Y, vein.Z)))
                SpawnOreVein(vein);
    }

    private void SpawnOreVein(Data.Entities.OreVein vein)
    {
        var pos = new Vector3Int(vein.X, vein.Y, vein.Z);
        var chunk = new Vector3Int(FloorDiv(pos.X, ChunkSize), FloorDiv(pos.Y, ChunkSize), FloorDiv(pos.Z, ChunkSize));
        var local = new Vector3Int(pos.X - chunk.X * ChunkSize, pos.Y - chunk.Y * ChunkSize, pos.Z - chunk.Z * ChunkSize);
        var voxel = ChunkManager.GetVoxel(chunk, local);

        if (voxel == WorldChunk.Air && !_devices.Any(device => device.X == pos.X && device.Y == pos.Y && device.Z == pos.Z))
        {
            ChunkManager.SetVoxel(chunk, local, Data.InitialOreVeins.Block);
            voxel = Data.InitialOreVeins.Block;
        }

        var (entityName, treeType) = vein.Kind == Data.Entities.OreVeinKind.Keystone
            ? ("SparseTreeKeystoneOre", "Keystone_Deposit")
            : ("SparseTreeMetalOre", "Metal_Deposit");

        if (!Data.InitialOreVeins.IsRock(voxel) || !EntityManager.TryCreateEntity(entityName, out var entity))
            return;

        if (!entity.TryGetComponent<ClientSparseTreeComponent>(out var sparseTree)
            || !entity.TryGetComponent<MaterialCompositionComponent>(out var material))
        {
            EntityManager.RemoveEntity(entity.Id);
            return;
        }

        sparseTree.TreeType = Util.ComputeCrc32(treeType);
        sparseTree.IsVoxelOwner = true;
        sparseTree.Description = [new SparseTreePart(pos, ClientSparseTreeComponent.SizeProfileFor(Definition.MapSizeChunks.X * ChunkSize, Definition.MapSizeChunks.Z * ChunkSize), OreVeinPart, OreVeinFacing, false, voxel)];
        sparseTree.PartsDestroyed = [false];
        material.MaterialList = [(uint)vein.Material];
        _oreVeins[pos] = entity.Id;
    }

    private void SpawnSparseTree(WorldMapEntityData spec)
    {
        if (!EntityManager.TryCreateEntity(spec.Name, out var entity))
            return;

        if (!entity.TryGetComponent<ClientSparseTreeComponent>(out var sparseTree)
            || !entity.TryGetComponent<MaterialCompositionComponent>(out var material))
        {
            EntityManager.RemoveEntity(entity.Id);
            return;
        }

        var sizeProfile = ClientSparseTreeComponent.SizeProfileFor(Definition.MapSizeChunks.X * ChunkSize, Definition.MapSizeChunks.Z * ChunkSize);

        sparseTree.TreeType = Util.ComputeCrc32(spec.TreeType ?? spec.Name);
        var blocks = spec.SparseParts!.Select(part => new Vector3Int(part.X, part.Y, part.Z)).ToList();
        var originalVoxel = sparseTree.IsVoxelOwner ? TreeGrowth.TreeVoxel : WorldChunk.Air;

        sparseTree.Description = [.. spec.SparseParts!.Select(part =>
            new SparseTreePart(new Vector3Int(part.X, part.Y, part.Z), sizeProfile, part.Part, part.Facing, false,
                sparseTree.IsVoxelOwner ? originalVoxel : ChunkManager.GetVoxel(new Vector3Int(part.X, part.Y, part.Z))))];
        sparseTree.PartsDestroyed = [.. blocks.Select(block => ChunkManager.HasEdit(block) && ChunkManager.GetVoxel(block) is var voxel && (sparseTree.IsVoxelOwner ? voxel != TreeGrowth.TreeVoxel : voxel == WorldChunk.Air))];

        if (sparseTree.IsVoxelOwner)
        {
            foreach (var (block, gone) in blocks.Zip(sparseTree.PartsDestroyed))
            {
                if (gone)
                    continue;

                ChunkManager.SetVoxelUnsaved(block, TreeGrowth.TreeVoxel);
                _treeLoot[block] = TreeLootTable(spec.TreeType ?? spec.Name);
            }

            _treeBlocks[entity.Id] = blocks;
        }
        else
            for (var index = 0; index < blocks.Count; index++)
            {
                if (!_coveredBlocks.TryGetValue(blocks[index], out var covers))
                    _coveredBlocks[blocks[index]] = covers = [];

                covers.Add((entity.Id, index));
            }

        var materials = spec.Materials ?? (spec.TreeType?.StartsWith("Ivy", StringComparison.OrdinalIgnoreCase) == true
            ? [TerrainGenerator.MaterialOf(Definition.Spec, "Plant", 0) ?? "Plant_Green"] : []);
        material.MaterialList = [.. materials.Select(name => Util.ComputeCrc32(name))];
    }

    private List<string>? SceneryMaterials(WorldMapEntityData spec) => spec.Materials is { Count: > 0 }
        ? spec.Materials : TerrainGenerator.PaletteMaterials(Definition.Spec, spec.Name, TerrainGenerator.HashCode(spec.X, spec.Y, spec.Z));

    private void SpawnSea(int level, int floor)
    {
        if (!EntityManager.TryCreateEntity("SeaLevel", out var entity))
            return;

        if (!entity.TryGetComponent<SeaLevelComponent>(out var sea))
        {
            EntityManager.RemoveEntity(entity.Id);
            return;
        }

        sea.SeaLevel = level;
        sea.SeaFloorLevel = floor;
        _seaLevel = level;
        _sea = entity;
    }

    public void SendSea(PlayerConnection connection)
    {
        if (_sea is null)
            return;

        connection.Send(new EntityAdd
        {
            Id = _sea.Id,
            NameHash = Util.ComputeCrc32(_sea.Name),
            SyncData = _sea.GetSyncData(newEntity: true)
        });

        Console.WriteLine($"[WorldManager] Sent the sea, level {_seaLevel}, to {connection.CharacterName}.");
    }

    public bool IsUnderwater(Vector3 position)
    {
        var voxel = new Vector3Int((int)MathF.Floor(position.X), (int)MathF.Floor(position.Y), (int)MathF.Floor(position.Z));
        var size = Definition.MapSizeChunks;

        if (voxel.X < 0 || voxel.Z < 0 || voxel.X >= size.X * ChunkSize || voxel.Z >= size.Z * ChunkSize)
            return position.Y < _seaLevel;

        return ChunkManager.GetVoxel(voxel) == WaterVoxel;
    }

    public byte GetVoxelByTouchId(uint touchId) => ChunkManager.GetVoxel(CellOfTouchId(touchId));

    public Vector3Int CellOfTouchId(uint touchId)
    {
        var sizeX = (uint)(Definition.MapSizeChunks.X * ChunkSize);
        var sizeZ = (uint)(Definition.MapSizeChunks.Z * ChunkSize);
        var layer = sizeX * sizeZ;
        var row = touchId % layer;

        return new Vector3Int((int)(row % sizeX), (int)(touchId / layer), (int)(row / sizeX));
    }

    public float FallDamageScale(Vector3 position)
    {
        var below = new Vector3Int((int)MathF.Floor(position.X), (int)MathF.Floor(position.Y - GroundProbe), (int)MathF.Floor(position.Z));

        return ChunkManager.GetVoxel(below) is HoneyVoxel or HexapusVoxel ? SoftLandingScale : 1f;
    }

    public bool IsOreVein(int entityId) => _oreVeins.ContainsValue(entityId);

    public bool HasOreVein(Vector3Int block) => _oreVeins.ContainsKey(block);

    public Entity? TakeOreVein(Vector3Int block)
    {
        if (!_oreVeins.Remove(block, out var entityId))
            return null;

        return EntityManager.TryGetEntity(entityId, out var entity) ? entity : null;
    }

    public void SaveLogic()
    {
        lock (_devicesLock)
            SaveDevices();
    }

    private void SaveDevices()
    {
        _devicesRevision++;

        if (Info.IsPersistent)
            WorldStore.SaveDevices(Info.Id, _devices.Select(ToRecord));
    }

    private static Data.Entities.PlacedDevice ToRecord(PlacedDevice device) => new()
    {
        ItemCrc = device.ItemCrc,
        X = device.X,
        Y = device.Y,
        Z = device.Z,
        OwnerCharacterId = device.Owner,
        Materials = [.. device.Materials.Select(m => (long?)m)],
        Items = JsonSerializer.Serialize(device.Items),
        Face = device.Face,
        Yaw = device.Yaw,
        DoorOpen = device.DoorOpen,
        Logic = JsonSerializer.Serialize(device.Logic),
        ReferenceId = device.ReferenceId
    };

    private static PlacedDevice FromRecord(Data.Entities.PlacedDevice record)
        => new((uint)record.ItemCrc, record.X, record.Y, record.Z, record.OwnerCharacterId, [.. record.Materials.Select(m => (uint?)m)], record.Face, record.Yaw)
        {
            Items = JsonSerializer.Deserialize<List<StoredItem?>>(record.Items) ?? [],
            DoorOpen = record.DoorOpen,
            ReferenceId = record.ReferenceId,
            Logic = JsonSerializer.Deserialize<LogicNetwork.StoredNode>(record.Logic) ?? new()
        };

    private const int ChunkSize = 32;

    private static int FloorDiv(int value, int divisor) => (int)Math.Floor(value / (double)divisor);

    private const string FtueEvaSpawner = "OldCity_GladiatorSpawner_1";
    private const float FtueStartBehindEva = 2f;

    public (Vector3 Position, float YawDegrees) GetPlayerLandingPoint(Guid? character = null)
    {
        if (Match?.PointFor(character) is { } matchPoint)
            return matchPoint;

        if (Info.Kind == Data.Entities.WorldKind.CharacterCreation && _playerStart is { } deck)
            return (deck.Position, deck.Yaw);

        if (_playerStart is { } start && (Airship is null || Info.Kind == Data.Entities.WorldKind.Ftue))
            return (SpawnFinder.FindStandingPoint(ChunkManager, start.Position, Definition.MapSizeChunks, LandingSearchRadius)
                ?? SpawnFinder.FindSafeSpawnPoint(ChunkManager, Definition.MapSizeChunks), start.Yaw);

        if (Airship is null || !Airship.TryGetComponent<TransformComponent>(out var transform))
            return (SpawnFinder.FindSafeSpawnPoint(ChunkManager, Definition.MapSizeChunks), 0f);

        var (point, yaw) = Airship.TryGetComponent<LandingPadComponent>(out var landingPad)
            ? landingPad.GetLandingPoint(transform.Position, transform.YawDegrees)
            : (transform.Position, transform.YawDegrees);

        var standing = SpawnFinder.FindStandingPoint(ChunkManager, point, Definition.MapSizeChunks, LandingSearchRadius)
            ?? SpawnFinder.FindSafeSpawnPoint(ChunkManager, Definition.MapSizeChunks);

        return (standing, yaw);
    }

    public (Vector3 Position, float YawDegrees) GetRespawnPoint(Guid? character)
    {
        float[]? checkpoint;

        lock (_checkpoints)
            checkpoint = character is Guid id && _checkpoints.TryGetValue(id, out var saved) ? saved : null;

        if (checkpoint is not { Length: 3 })
            return GetPlayerLandingPoint(character);

        var point = new Vector3(checkpoint[0], checkpoint[1], checkpoint[2]);
        var standing = SpawnFinder.FindStandingPoint(ChunkManager, point, Definition.MapSizeChunks, CheckpointSearchRadius, CheckpointClearance);

        return standing is Vector3 found ? (found, 0f) : GetPlayerLandingPoint();
    }

    public void SetCheckpoint(Guid character, Entity checkpoint)
    {
        if (!checkpoint.TryGetComponent<TransformComponent>(out var transform))
            return;

        lock (_checkpoints)
            _checkpoints[character] = [transform.Position.X, transform.Position.Y, transform.Position.Z];

        if (Info.IsPersistent)
            WorldStore.SaveCheckpoint(Info.Id, character, transform.Position.X, transform.Position.Y, transform.Position.Z);

        Console.WriteLine($"[Checkpoint] {character} -> {checkpoint.Name}#{checkpoint.Id} at {transform.Position}");
    }

    private void SpawnEntitiesFromMap(List<WorldMapEntityData> entities, out (Vector3 Position, float Yaw)? airship)
    {
        airship = null;

        int spawned = 0;

        var removedMapDevices = Info.IsIsland
            ? WorldStore.LoadRemovedMapDevices(Info.Id).Select(device => (ItemCrc: (uint)device.ItemCrc, device.X, device.Y, device.Z)).ToHashSet()
            : [];

        foreach (var spec in entities)
        {
            if (string.IsNullOrWhiteSpace(spec.Name))
                continue;

            if (spec.OnlyIn is { Length: > 0 } && !string.Equals(spec.OnlyIn, Info.Kind.ToString(), StringComparison.OrdinalIgnoreCase))
                continue;

            if (removedMapDevices.Contains((Util.ComputeCrc32(spec.Name), spec.X, spec.Y, spec.Z)))
                continue;

            var position = DeviceTable.TryGetByEntity(spec.Name, out var mapDevice)
                ? DeviceTable.Origin(mapDevice, new Vector3Int(spec.X, spec.Y, spec.Z), spec.Yaw ?? 0f)
                : new Vector3(spec.X + 0.5f, spec.Y, spec.Z + 0.5f);

            if (string.Equals(spec.Name, "Airship", StringComparison.OrdinalIgnoreCase) && spec.Tags is null)
            {
                airship = (position, spec.Yaw ?? 0f);
                continue;
            }

            if (string.Equals(spec.Name, "TimeOfDay", StringComparison.OrdinalIgnoreCase))
                continue;

            if (string.Equals(spec.Name, "Player", StringComparison.OrdinalIgnoreCase))
            {
                _playerStart = (position, spec.Yaw ?? 0f);
                continue;
            }

            if (EntitySpawnerTable.TryGet(spec.Name, out var spawner))
            {
                _spawners[spawner.Name] = (position, spec.Yaw ?? 0f);

                if (spawner.SpawnsAtStart)
                    SpawnFromSpawner(spawner);

                continue;
            }

            var isTrigger = spec.Proximity is { Length: > 0 } || spec.Name.StartsWith(TriggerPrefix, StringComparison.Ordinal);

            if (isTrigger || AreaEntities.Contains(spec.Name))
            {
                var half = spec.Bounds is [var halfX, var halfY, var halfZ] ? new Vector3(halfX, halfY, halfZ) : DefaultAreaHalf;
                _areas.Add(new MapArea(spec.Proximity ?? spec.Name, position, position - half, position + half));

                if (isTrigger)
                    continue;
            }

            if (string.Equals(spec.Name, "SeaLevel", StringComparison.OrdinalIgnoreCase))
            {
                SpawnSea(spec.SeaLevel ?? 0, spec.SeaFloorLevel ?? 0);
                continue;
            }

            if (spec.Name is TerrainGenerator.OreEntity or TerrainGenerator.KeystoneEntity && spec.SparseParts is null && spec.Materials is [var veinMaterial])
            {
                _mapVeins.Add((new Vector3Int(spec.X, spec.Y, spec.Z), spec.Name == TerrainGenerator.OreEntity ? Data.Entities.OreVeinKind.Metal : Data.Entities.OreVeinKind.Keystone, veinMaterial));
                continue;
            }

            if (spec.SparseParts is { Count: > 0 })
            {
                SpawnSparseTree(spec);
                continue;
            }

            if (spec.TreeType is { Length: > 0 })
            {
                _mapTrees.Add(spec);
                continue;
            }

            var creature = SpawnCreature(spec.Name, position);

            if (spec.Items is { Count: > 0 } && creature.Count > 0)
                FillInventory(creature[^1], spec.Items, spec.UnlimitedItems);

            if (spec.UnlimitedItems && creature.Count > 0)
            {
                _stock.Add(creature[^1].Id);

                if (creature[^1].TryGetComponent<ClientPerUserInventoryStoreComponent>(out var stockStore))
                    stockStore.IsLootFountain = false;
            }

            if (spec.MentalState is { Length: > 0 } && creature.Count > 0)
                SetMentalState(creature[^1], spec.MentalState);

            if (spec.Yaw is float yaw && creature.Count > 0)
                SetYaw(creature[^1], yaw);

            if (spec.Model is not null && creature.Count > 0 && creature[^1].TryGetComponent<ClientNodeComponent>(out var node))
                node.NodeCrc = Util.ComputeCrc32(spec.Model);

            if (spec.Tags is { Count: > 0 } && creature.Count > 0 && creature[^1].TryGetComponent<TagsComponent>(out var mapTags))
                mapTags.TagList = [.. mapTags.TagList.Union(spec.Tags.Select(tag => Util.ComputeCrc32(tag)))];

            if (spec.Cells is { Count: > 0 } && creature.Count > 0)
                LinkEditableCells(creature[^1], spec);

            if (spec.Pitch is float pitch && creature.Count > 0 && creature[^1].TryGetComponent<TransformComponent>(out var tilted))
            {
                var centre = tilted.Position + new Vector3(0f, 0.5f, 0f);
                var (tilt, turn) = (pitch * MathF.PI / 180f, (spec.Yaw ?? 0f) * MathF.PI / 180f);
                tilted.PitchDegrees = pitch;
                tilted.Position = centre - 0.5f * new Vector3(MathF.Sin(tilt) * MathF.Sin(turn), MathF.Cos(tilt), MathF.Sin(tilt) * MathF.Cos(turn));
            }

            if (creature.Count > 0)
                GiveToIslandOwner(creature[^1]);

            if (creature.Count > 0 && DeviceTable.TryGetByEntity(spec.Name, out var linkedDevice))
            {
                FillLinkedVoxels(creature[^1], linkedDevice);

                var nameHash = Util.ComputeCrc32(spec.Name);
                SetDeviceItemSpec(creature[^1], nameHash, SceneryMaterials(spec) is { Count: > 0 } deviceMaterials
                    ? [.. deviceMaterials.Select(name => (uint?)Util.ComputeCrc32(name))]
                    : MaterialTable.TryGet(nameHash, out var mapMaterials) ? mapMaterials : []);

                if (Info.IsIsland)
                    _islandMapDevices[creature[^1].Id] = (nameHash, spec.X, spec.Y, spec.Z);
            }
            else if (creature.Count > 0 && MaterialTable.TryGet(Util.ComputeCrc32(spec.Name), out var generatedMaterials))
            {
                var materials = SceneryMaterials(spec);
                SetItemSpec(creature[^1], Util.ComputeCrc32(spec.Name), materials is null ? generatedMaterials : [.. materials.Select(name => (uint?)Util.ComputeCrc32(name))]);
            }

            if (creature.Count == 0)
            {
                Console.WriteLine($"[WorldManager] Unknown entity name '{spec.Name}' in WorldMap.json, skipping.");
                continue;
            }

            if (Info.IsAdventure && spec.Items is null && LootChests.TableOf(spec.Name) is not null)
                LootChests.Setup(creature[^1], spec.Quest is not null);

            if (spec.Node is not null || spec.WiredFrom is not null)
                _mapNodes.Add((creature[^1], spec.Node, spec.WiredFrom ?? []));

            _mapCreatureSpawns[creature[^1].Id] = (position, spec.Yaw, spec.SpawnParams);
            Landmarks.Spawned(creature[^1], spec, position);

            if (Info.IsAdventure && creature[^1].TryGetComponent<NPCNarrativeComponent>(out var talk) && MapSettings.AdventureOf(Definition.Spec) is { } adventure)
                talk.NarrativeListCRC = FtueScript.AdventureListOf(adventure, spec.Name) ?? talk.NarrativeListCRC;

            if (spec.Spawns is { Count: > 0 })
                _markerSpawns[creature[^1].Id] = spec.Spawns;

            spawned++;
        }

        Landmarks.Link(EntityManager);

        Console.WriteLine($"[WorldManager] Spawned {spawned}/{entities.Count} entities from WorldMap.json.");
    }

    private void FillInventory(Entity container, List<string> itemSpecs, bool unlimited)
    {
        if (!container.TryGetComponent<ClientInventoryComponent>(out var inventory))
            return;

        var firstSlot = (int)ClientEquippedItemComponent.SlotCount;
        List<int> items = [.. Enumerable.Repeat(0, firstSlot), .. itemSpecs
            .Take(inventory.MaxInventorySlots)
            .Select(spec => spec.Split('/'))
            .Select(spec => PlayerInitializer.CreateInventoryItem(EntityManager, Util.ComputeCrc32(spec[0]), 1,
                materialOverrides: [.. spec.Skip(1).Select(material => (uint?)Util.ComputeCrc32(material))], unlimited: unlimited)?.Id ?? 0)];

        inventory.InventoryEntityList = [.. items, .. Enumerable.Repeat(0, Math.Max(0, inventory.SlotTotal - items.Count))];
    }

    public (Vector3 Position, string? SpawnParams)? MapSpawnOf(int entityId)
        => _mapCreatureSpawns.TryGetValue(entityId, out var spawn) ? (spawn.Position, spawn.SpawnParams) : null;

    public List<Entity> RespawnMapCreature(Entity creature)
    {
        if (!_mapCreatureSpawns.Remove(creature.Id, out var spawn))
            return [];

        var entities = SpawnCreature(creature.Name, spawn.Position);

        if (entities.Count > 0)
        {
            _mapCreatureSpawns[entities[^1].Id] = spawn;
            Landmarks.Respawned(creature, entities[^1]);

            if (DeviceTable.TryGetByEntity(creature.Name, out var device))
            {
                FillLinkedVoxels(entities[^1], device);
                SetDeviceItemSpec(entities[^1], Util.ComputeCrc32(creature.Name), [.. ResourcePickups.MaterialsOf(creature)]);
            }

            if (spawn.Yaw is float yaw)
                SetYaw(entities[^1], yaw);

            PlaceDeviceVoxels(entities[^1]);

            if (creature.TryGetComponent<CharacterStateComponent>(out var oldState)
                && entities[^1].TryGetComponent<CharacterStateComponent>(out var newState))
                newState.CharacterMentalStateId = oldState.CharacterMentalStateId;
        }

        return entities;
    }

    private static void SetYaw(Entity entity, float yaw)
    {
        if (entity.TryGetComponent<SmoothedTransformComponent>(out var smoothedTransform))
            smoothedTransform.YawDegrees = yaw;
        else if (entity.TryGetComponent<TransformComponent>(out var transform))
            transform.YawDegrees = yaw;
    }

    private static void SetMentalState(Entity creature, string mentalState)
    {
        var state = Array.FindIndex(CharacterStateComponent.MentalStates, name => name.Equals(mentalState, StringComparison.OrdinalIgnoreCase));

        if (state < 0 || !creature.TryGetComponent<CharacterStateComponent>(out var characterState))
        {
            Console.WriteLine($"[WorldManager] {creature.Name}#{creature.Id}: mental state '{mentalState}' not set");
            return;
        }

        characterState.CharacterMentalStateId = (byte)state;
    }

    public List<Entity> SpawnCreature(string name, Vector3 position)
    {
        var loadoutItems = CreatureLoadoutTable.CreateItems(name, EntityManager);

        if (!EntityManager.TryCreateEntity(name, out var entity))
        {
            foreach (var item in loadoutItems)
                if (item.Item is { } itemEntity)
                    EntityManager.RemoveEntity(itemEntity);

            return [];
        }

        if (Info.IsAdventure && entity.TryGetComponent<ClientPickupComponent>(out var pickup))
            pickup.CanBePickedUp = false;

        if (entity.TryGetComponent<SmoothedTransformComponent>(out var smoothedTransform))
            smoothedTransform.Position = position;
        else if (entity.TryGetComponent<TransformComponent>(out var transform))
            transform.Position = position;

        CreatureLoadoutTable.Equip(entity, loadoutItems);
        Combat.ApplyMaxHealth(entity);
        NpcShops.Fill(entity);

        return [.. loadoutItems.Select(item => item.Item).OfType<Entity>(), entity];
    }

    private const int TallestTree = 32;

    private bool IsFreeForTree(Vector3Int block)
        => ChunkManager.HasEdit(block) || ChunkManager.GetVoxel(block) is WorldChunk.Air or TreeGrowth.TreeVoxel;

    public Entity? SpawnTree(string typeName, Vector3Int root, int seed, bool fromMap, IReadOnlyList<string>? materials = null, int? length = null)
    {
        if (!TreeTable.TryGet(typeName, out var type))
        {
            Console.WriteLine($"[Trees] Unknown tree type '{typeName}' at {root}, skipped.");
            return null;
        }

        var room = 1;

        while (room < TallestTree && IsFreeForTree(root + new Vector3Int(0, room, 0)))
            room++;

        var parts = TreeGrowth.Grow(type, new Random(seed), room, length);
        var blocks = parts.Select(part => root + part.Block).ToList();

        if (parts.Count == 0
            || !fromMap && blocks.Any(block => ChunkManager.GetVoxel(block) != WorldChunk.Air))
            return null;

        var destroyed = blocks.Select(block => fromMap && ChunkManager.HasEdit(block) && ChunkManager.GetVoxel(block) != TreeGrowth.TreeVoxel).ToList();

        for (var i = 0; i < parts.Count; i++)
            destroyed[i] |= parts[i].Part.ParentIndex >= 0 && destroyed[parts[i].Part.ParentIndex];

        foreach (var (block, gone) in blocks.Zip(destroyed))
            if (!gone)
                ChunkManager.SetVoxelUnsaved(block, TreeGrowth.TreeVoxel);

        var template = type.Name switch
        {
            "Vine" => "TreeVine",
            "Metal_Deposit" => "TreeMetalOre",
            "Keystone_Deposit" => "TreeKeystoneOre",
            _ when type.Name.StartsWith("Ivy", StringComparison.OrdinalIgnoreCase) => "TreeIvy",
            _ => "Tree"
        };

        if (!EntityManager.TryCreateEntity(template, out var entity)
            || !entity.TryGetComponent<ClientTreeComponent>(out var tree))
            return null;

        if (entity.TryGetComponent<TransformComponent>(out var transform))
            transform.Position = new Vector3(root.X, root.Y, root.Z);

        if (entity.TryGetComponent<MaterialCompositionComponent>(out var composition))
        {
            var (wood, leaves, flower) = MapSettings.TreeMaterials(Definition.Spec, seed);

            composition.MaterialList = type.Name switch
            {
                "DesertCactus" => [leaves, flower],
                "Vine" => [leaves],
                _ => [wood, leaves]
            };

            if (materials is { Count: > 0 })
                composition.MaterialList = [.. materials.Select(name => Util.ComputeCrc32(name))];
        }

        tree.TreeType = type.Crc;
        tree.Description = [.. parts.Select(part => part.Part)];
        tree.PartsDestroyed = destroyed;
        _treeBlocks[entity.Id] = blocks;

        foreach (var block in blocks)
            _treeLoot[block] = TreeLootTable(type.Name);

        Console.WriteLine($"[Trees] {type.Name} #{entity.Id} at {root}: {parts.Count} parts, {destroyed.Count(gone => gone)} already cut (seed {seed})");

        return entity;
    }

    private static string TreeLootTable(string typeName) => typeName switch
    {
        "DesertCactus" => "Tree_Cactus_LootTable",
        "BambooTree" => "Bamboo_LootTable",
        "Vine" => "Vine_LootTable",
        _ => "Tree_Trunk_LootTable"
    };

    private static string? LeavesLootTable(uint treeType) => TreeTable.NameOf(treeType) switch
    {
        "ForestTree" or "PalmTree" or "BambooTree" => "Tree_Leaves_LootTable",
        "MountainTree" => "Tree_Pine_Leaves_LootTable",
        _ => null
    };

    public bool IsDugEntity(int entityId) => _treeBlocks.ContainsKey(entityId) || _editableEntities.ContainsKey(entityId) || IsOreVein(entityId);

    public sealed record MapArea(string Name, Vector3 Position, Vector3 Min, Vector3 Max);

    public IReadOnlyList<MapArea> Areas => _areas;

    public Vector3? AreaPosition(string name) => _areas.FirstOrDefault(area => area.Name == name)?.Position;

    public string? EditableEntityAt(Vector3Int voxel) => _editableEntities.Values.FirstOrDefault(entity => entity.Cells.ContainsKey(voxel)).Name;

    private void DropCover(Vector3Int voxel)
    {
        if (!_coveredBlocks.TryGetValue(voxel, out var covers) || ChunkManager.GetVoxel(voxel) != WorldChunk.Air)
            return;

        _coveredBlocks.Remove(voxel);

        foreach (var (id, index) in covers)
            if (EntityManager.TryGetEntity(id, out var entity) && entity.TryGetComponent<ClientSparseTreeComponent>(out var cover))
                cover.PartsDestroyed = [.. cover.PartsDestroyed.Select((gone, part) => gone || part == index)];
    }

    public void VoxelChanged(Vector3Int voxel)
    {
        DropCover(voxel);

        foreach (var (id, editable) in _editableEntities)
            if (editable.Cells.ContainsKey(voxel) && EntityManager.TryGetEntity(id, out var entity) && entity.TryGetComponent<ClientVoxelLinkComponent>(out var voxelLink))
                voxelLink.Voxels = [.. editable.Cells.Where(cell => ChunkManager.GetVoxel(cell.Key) == cell.Value.VoxelType).Select(cell => cell.Value)];
    }

    private void LinkEditableCells(Entity entity, WorldMapEntityData spec)
    {
        if (!entity.TryGetComponent<ClientVoxelLinkComponent>(out var voxelLink) || !entity.TryGetComponent<TransformComponent>(out var transform))
            return;

        Vector3Int At(int x, int y, int z) => ClientVoxelLinkComponent.WorldCell(transform.Position, transform.YawDegrees, new Vector3Int(x, y, z));

        var origin = At(0, 0, 0);
        var (alongX, alongZ) = (At(1, 0, 0) - origin, At(0, 0, 1) - origin);
        HashSet<Vector3Int> cells = [.. spec.Cells!.Select(cell => new Vector3Int(cell[0], cell[1], cell[2]))];

        var linked = cells.ToDictionary(cell => cell, cell => (cell - origin) is var offset ? new LinkedVoxel(
            new Vector3Int(offset.X * alongX.X + offset.Z * alongX.Z, offset.Y, offset.X * alongZ.X + offset.Z * alongZ.Z),
            spec.CellBlock ?? WorldChunk.Air) : default);
        voxelLink.Voxels = [.. linked.Values];
        _editableEntities[entity.Id] = (spec.Name, linked);
    }

    public bool FirstAreaEntry(string name) => _enteredAreas.Add(name);

    public IReadOnlyList<TreeDrop> CutTreeBlock(Vector3Int block)
    {
        if (!_treeLoot.Remove(block, out var table))
            return [];

        foreach (var (id, blocks) in _treeBlocks)
        {
            if (!blocks.Contains(block) || !EntityManager.TryGetEntity(id, out var entity))
                continue;

            var materials = entity.TryGetComponent<MaterialCompositionComponent>(out var composition) ? composition.MaterialList : [];
            var trunk = materials.Length > 0 ? materials[0] : null;

            if (entity.TryGetComponent<ClientSparseTreeComponent>(out var sparseTree))
            {
                sparseTree.PartsDestroyed = [.. sparseTree.PartsDestroyed.Select((gone, index) => gone || blocks[index] == block)];
                return [new TreeDrop(table, trunk)];
            }

            if (entity.TryGetComponent<ClientTreeComponent>(out var tree))
                return FellTree(tree, blocks, block, table, trunk, materials.Length > 1 ? materials[1] : trunk);
        }

        return [new TreeDrop(table, null)];
    }

    public IEnumerable<TreeDrop> StandingTrees()
    {
        foreach (var (id, blocks) in _treeBlocks)
        {
            if (!EntityManager.TryGetEntity(id, out var entity))
                continue;

            var materials = entity.TryGetComponent<MaterialCompositionComponent>(out var composition) ? composition.MaterialList : [];
            var trunk = materials.Length > 0 ? materials[0] : null;
            var tree = entity.TryGetComponent<ClientTreeComponent>(out var grown) ? grown : null;
            var leavesTable = tree?.TreeType is { } type ? LeavesLootTable(type) : null;

            for (var index = 0; index < blocks.Count; index++)
                if (tree is not null && index < tree.Description.Count && tree.Description[index].IsDecoration)
                {
                    if (leavesTable is not null)
                        yield return new TreeDrop(leavesTable, materials.Length > 1 ? materials[1] : trunk);
                }
                else if (_treeLoot.TryGetValue(blocks[index], out var table))
                    yield return new TreeDrop(table, trunk);
        }
    }

    private List<TreeDrop> FellTree(ClientTreeComponent tree, List<Vector3Int> blocks, Vector3Int cut, string table, uint? trunk, uint? leaves)
    {
        var destroyed = tree.PartsDestroyed.ToArray();
        var falls = new bool[destroyed.Length];
        var fallen = new HashSet<Vector3Int>();
        var drops = new List<TreeDrop>();

        for (var index = 0; index < destroyed.Length; index++)
        {
            var part = tree.Description[index];
            falls[index] = blocks[index] == cut || part.ParentIndex >= 0 && falls[part.ParentIndex];

            if (!falls[index] || destroyed[index])
                continue;

            destroyed[index] = true;

            if (part.IsDecoration)
            {
                if (tree.TreeType is { } type && LeavesLootTable(type) is { } leavesTable)
                    drops.Add(new TreeDrop(leavesTable, leaves));
            }
            else
                drops.Add(new TreeDrop(table, trunk));

            if (blocks[index] != cut)
                fallen.Add(blocks[index]);
        }

        tree.PartsDestroyed = destroyed;

        var cleared = fallen.Where(block => _treeLoot.Remove(block) && ChunkManager.GetVoxel(block) == TreeGrowth.TreeVoxel).ToList();

        if (cleared.Count > 0)
            ChunkManager.SetVoxels([.. cleared.Select(block => (block, WorldChunk.Air))]);

        foreach (var block in cleared)
        {
            VoxelRegeneration.TryRemove(block, out _);

            if (VoxelDamage.TryRemove(block, out _) && UpdateVoxelDamage.TryPackVoxelId(Definition, block, out var voxelId))
                _playerConnectionManager.BroadcastToAll(new RemoveVoxelDamage { VoxelId = voxelId });
        }

        Console.WriteLine($"[Trees] cut at {cut}: {drops.Count} parts gone, {cleared.Count} blocks fell");
        return drops;
    }

    public void SendInitialChunks(PlayerConnection connection)
    {
        ArgumentNullException.ThrowIfNull(connection);

        Console.WriteLine("[SendInitialChunks] Entered.");

        var chunkSyncData = ChunkManager.GetAllChunkSyncData().ToList();

        Console.WriteLine($"[SendInitialChunks] Found {chunkSyncData.Count} chunk(s) to sync.");

        var beginSync = new BeginSync
        {
            NumChunksToSync = chunkSyncData.Count
        };

        Console.WriteLine($"[SendInitialChunks] Sending BeginSync (NumChunksToSync={beginSync.NumChunksToSync})...");

        connection.Send(beginSync);

        Console.WriteLine("[SendInitialChunks] BeginSync sent. Starting chunk loop.");

        foreach (var chunkSync in chunkSyncData)
        {
            var chunkSyncStream = chunkSync.Serialize();
            chunkSyncStream.PrintHex(out var chunkSyncHex);
            Console.WriteLine($"[SendInitialChunks] ChunkSync Coords={chunkSync.Coords} "
                + $"Data1Len={chunkSync.Data1?.Length} Data2Len={chunkSync.Data2?.Length} "
                + $"({chunkSyncStream.GetNumberOfBytesUsed()} bytes, "
                + $"{chunkSyncStream.GetNumberOfBitsUsed()} bits used): "
                + $"{(chunkSyncHex.Length > 200 ? chunkSyncHex[..200] + "..." : chunkSyncHex)}");

            connection.Send(chunkSync);
        }
    }

    public void SendInitialEntities(PlayerConnection connection, Entity player, PlayerInitializer playerInitializer)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(player);
        ArgumentNullException.ThrowIfNull(playerInitializer);

        if (connection.CharacterId is not { } characterId)
        {
            Console.WriteLine($"[Auth] {connection.Guid}: no character for this connection (no valid SetUserToken), sending QuitGame.");
            connection.Send(new QuitGame());
            return;
        }

        playerInitializer.InitializePlayer(player, characterId, connection.CharacterName ?? connection.AccountName ?? "");
        connection.LeftHandBlockId = playerInitializer.BlockInHand(player, ClientEquippedItemComponent.Slot.LeftHand);
        connection.RightHandBlockId = playerInitializer.BlockInHand(player, ClientEquippedItemComponent.Slot.RightHand);

        if (player.TryGetComponent<SmoothedTransformComponent>(out var transform))
            connection.LookYaw = transform.YawDegrees;

        connection.LookPitch = PlayerSaveStore.Load(characterId)?.LookPitch ?? 0f;

        connection.IsPlayerInitialized = true;

        GameEvents.Record("player.join", Info.Id, characterId, new { kind = Info.Kind.ToString(), template = Info.Template });
        WorldStore.SetOnline(characterId, Info.Id);
        Groups.Entered(connection);
        SystemFriends.Entered(connection);
        Guilds.Refresh(connection);
        IslandPublishing.Entered(connection);

        if (PublishStore.HasDemoIsland)
            connection.Send(new SetUGCIslandListForFTUE { IslandUuids = [DemoIsland.WorldId] });

        Match?.Entered(connection);
        connection.Server.Queues.Entered(connection);
        connection.World?.SyncBeforeEntering(connection);

        foreach (var entity in InventoryFirst(EntityManager.Entities).Where(entity => entity != _sea))
        {
            var entityAdd = new EntityAdd
            {
                Id = entity.Id,
                NameHash = Util.ComputeCrc32(entity.Name),
                SyncData = entity.GetSyncData(newEntity: true, includeOwnerOnly: entity == player)
            };

            var entityAddStream = entityAdd.Serialize();
            entityAddStream.PrintHex(out var entityAddHex);
            Console.WriteLine($"[SendInitialEntities] EntityAdd Id={entityAdd.Id} Name='{entity.Name}' "
                + $"NameHash={entityAdd.NameHash} SyncDataBits={entityAdd.SyncData.GetNumberOfBitsUsed()} "
                + $"({entityAddStream.GetNumberOfBytesUsed()} bytes, "
                + $"{entityAddStream.GetNumberOfBitsUsed()} bits used): "
                + $"{(entityAddHex.Length > 200 ? entityAddHex[..200] + "..." : entityAddHex)}");

            connection.Send(entityAdd);
        }

        connection.Send(new ClientEntitiesSyncFinished());
    }

    public IEnumerable<Entity> InventoryFirst(IEnumerable<Entity> entities)
    {
        var sent = new HashSet<int>();
        var ordered = new List<Entity>();

        void Visit(Entity entity)
        {
            if (!sent.Add(entity.Id))
                return;

            InventoryComponent? inventory = entity.TryGetComponent<ClientInventoryComponent>(out var clientInventory)
                ? clientInventory
                : entity.TryGetComponent<InventoryComponent>(out var serverInventory) ? serverInventory : null;

            if (inventory is not null)
                foreach (var id in inventory.InventoryEntityList.Append(inventory.VaultInventoryEntity))
                    if (id != 0 && EntityManager.TryGetEntity(id, out var item))
                        Visit(item);

            foreach (var id in Mailbox.EntitiesOf(entity))
                if (EntityManager.TryGetEntity(id, out var attachments))
                    Visit(attachments);

            ordered.Add(entity);
        }

        foreach (var entity in entities)
            Visit(entity);

        return ordered;
    }

    public string TriggerEntitySpawner(string name, bool spawn)
    {
        if (!EntitySpawnerTable.TryGet(name, out var spawner))
            return $"Unknown entity spawner {name}.";

        if (!_spawners.ContainsKey(spawner.Name))
            return $"The map has no {spawner.Name}.";

        if (!spawn)
        {
            if (!_spawnedBySpawner.Remove(spawner.Name, out var ids))
                return $"{spawner.Name} has nothing spawned.";

            foreach (var id in ids)
            {
                if (EntityManager.TryGetEntity(id, out var leaving))
                    ClearDeviceVoxels(leaving);

                EntityManager.RemoveEntity(id);
                _playerConnectionManager.BroadcastToAll(new EntityRemoved { Id = id });
            }

            return $"{spawner.Name} despawned {spawner.Entity}.";
        }

        if (_spawnedBySpawner.ContainsKey(spawner.Name))
            return $"{spawner.Name} already has {spawner.Entity}.";

        var spawned = SpawnFromSpawner(spawner);

        foreach (var entity in spawned)
            _playerConnectionManager.BroadcastToAll(new EntityAdd
            {
                Id = entity.Id,
                NameHash = Util.ComputeCrc32(entity.Name),
                SyncData = entity.GetSyncData(newEntity: true)
            });

        if (spawned.Count > 0)
            PlaceDeviceVoxels(spawned[^1]);

        return $"{spawner.Name} spawned {spawner.Entity}.";
    }

    public string TriggerMarkerSpawn(Entity marker)
    {
        if (!_markerSpawns.Remove(marker.Id, out var names))
            return $"{marker.Name}#{marker.Id} has nothing to spawn.";

        if (Combat.PositionOf(marker) is not { } position)
            return $"{marker.Name}#{marker.Id} has no position.";

        foreach (var entity in names.SelectMany(name => SpawnCreature(name, position)))
        {
            GiveToIslandOwner(entity);
            _playerConnectionManager.BroadcastToAll(new EntityAdd
            {
                Id = entity.Id,
                NameHash = Util.ComputeCrc32(entity.Name),
                SyncData = entity.GetSyncData(newEntity: true)
            });
        }

        return $"{marker.Name}#{marker.Id} spawned {string.Join(", ", names)}.";
    }

    private void GiveToIslandOwner(Entity entity)
    {
        if (Info.Kind != Data.Entities.WorldKind.Adventure && Info.OwnerCharacterId is { } islandOwner
            && entity.TryGetComponent<ClientOwnerComponent>(out var owner)
            && (DeviceTable.TryGetByEntity(entity.Name, out _)
                || entity.TryGetComponent<ClientInteractionComponent>(out var interaction) && interaction.OwnerOnly))
            owner.Owner = islandOwner;
    }

    private List<Entity> SpawnFromSpawner(EntitySpawnerTable.Spawner spawner)
    {
        var (position, yaw) = _spawners[spawner.Name];
        var entities = SpawnCreature(spawner.Entity, position);

        if (entities.Count == 0)
        {
            Console.WriteLine($"[WorldManager] {spawner.Name} could not spawn {spawner.Entity}.");
            return entities;
        }

        SetYaw(entities[^1], yaw);
        GiveToIslandOwner(entities[^1]);
        _spawnedBySpawner[spawner.Name] = [.. entities.Select(entity => entity.Id)];
        Console.WriteLine($"[WorldManager] {spawner.Name} spawned {spawner.Entity}#{entities[^1].Id} at {position}.");

        return entities;
    }

    public void HitVoxel(Vector3Int voxel, DateTime now)
    {
        if (!VoxelDamage.ContainsKey(voxel) || VoxelRegeneration.ContainsKey(voxel))
            VoxelRegeneration[voxel] = now + VoxelRegenerationDelay;
    }

    public void RegenerateVoxels(DateTime now)
    {
        if (now < _nextVoxelRegeneration)
            return;

        _nextVoxelRegeneration = now + VoxelRegenerationInterval;

        foreach (var (voxel, from) in VoxelRegeneration)
        {
            if (now <= from)
                continue;

            var chunk = new Vector3Int(voxel.X / 32, voxel.Y / 32, voxel.Z / 32);
            var local = new Vector3Int(voxel.X % 32, voxel.Y % 32, voxel.Z % 32);
            var damage = VoxelDamage.GetValueOrDefault(voxel) - (float)(now - from).TotalSeconds * VoxelRegenerationPerSecond;

            if (damage > 0 && VoxelTable.TryGet(ChunkManager.GetVoxel(chunk, local), out var stats))
            {
                VoxelDamage[voxel] = damage;
                VoxelRegeneration[voxel] = now;

                if (UpdateVoxelDamage.For(Definition, voxel, stats.Durability - damage, 0) is { } update)
                    _playerConnectionManager.BroadcastToAll(update);

                continue;
            }

            VoxelDamage.TryRemove(voxel, out _);
            VoxelRegeneration.TryRemove(voxel, out _);

            if (UpdateVoxelDamage.TryPackVoxelId(Definition, voxel, out var voxelId))
                _playerConnectionManager.BroadcastToAll(new RemoveVoxelDamage { VoxelId = voxelId });
        }
    }

    public void Reset()
    {
        ((EntityManager)EntityManager).Clear();
        _stock.Clear();
        _projectors.Clear();
        _oreVeins.Clear();
        _mapCreatureSpawns.Clear();
        _islandMapDevices.Clear();
        _playerStart = null;
        _spawners.Clear();
        _mapTrees.Clear();
        _mapNodes.Clear();
        _mapVeins.Clear();
        _treeBlocks.Clear();
        _editableEntities.Clear();
        _treeLoot.Clear();
        _areas.Clear();
        Landmarks.Clear();
        _enteredAreas.Clear();
        _spawnedBySpawner.Clear();
        _markerSpawns.Clear();
        ChunkManager.ClearAll();
        InitializeWorld();
    }
}
