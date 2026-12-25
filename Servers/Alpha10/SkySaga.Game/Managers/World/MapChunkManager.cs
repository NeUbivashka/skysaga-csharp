using System.Linq;
using SkySaga.Game.Database;

namespace SkySaga.Game.Managers.World;

public class MapChunkManager(WorldInfo worldInfo, PlayerConnectionManager playerConnectionManager) : IMapChunkManager
{
    private const int ChunkSize = 32;

    private readonly Dictionary<Vector3Int, WorldChunk> _chunks = [];
    private readonly Dictionary<Vector3Int, byte> _edits = [];
    private readonly Lock _editsLock = new();
    private readonly PlayerConnectionManager _playerConnectionManager = playerConnectionManager ?? throw new ArgumentNullException(nameof(playerConnectionManager));

    public int Revision { get; private set; }

    public bool TryGetChunk(Vector3Int chunkPosition, [NotNullWhen(true)] out WorldChunk? chunk)
    {
        return _chunks.TryGetValue(chunkPosition, out chunk);
    }

    public WorldChunk GetOrCreateChunk(Vector3Int chunkPosition)
    {
        if (!_chunks.TryGetValue(chunkPosition, out var chunk))
        {
            chunk = new WorldChunk(chunkPosition);
            _chunks[chunkPosition] = chunk;
        }
        return chunk;
    }

    public void SetChunk(Vector3Int chunkPosition, WorldChunk chunk)
    {
        ArgumentNullException.ThrowIfNull(chunk);
        _chunks[chunkPosition] = chunk;
    }

    public void RemoveChunk(Vector3Int chunkPosition)
    {
        _chunks.Remove(chunkPosition);
    }

    public byte GetVoxel(Vector3Int chunkPosition, Vector3Int voxelPosition)
    {
        if (!TryGetChunk(chunkPosition, out var chunk))
            return WorldChunk.Air;

        return chunk.GetVoxel(voxelPosition);
    }

    public void SetVoxel(Vector3Int chunkPosition, Vector3Int voxelPosition, byte blockType, byte metaValue = 0x00)
    {
        var chunk = GetOrCreateChunk(chunkPosition);

        byte oldBlockType = chunk.GetVoxel(voxelPosition);

        chunk.SetVoxel(voxelPosition, blockType, metaValue);
        Revision++;
        RecordEdit(chunkPosition, voxelPosition, blockType);

        var partialSync = GetPartialChunkEditSync(chunkPosition, voxelPosition, oldBlockType, blockType);
        _playerConnectionManager.BroadcastToAll(partialSync);
    }

    public void SetVoxels(IReadOnlyCollection<(Vector3Int Position, byte Block)> voxels)
    {
        foreach (var group in voxels.GroupBy(voxel => Split(voxel.Position).Chunk))
        {
            var chunk = GetOrCreateChunk(group.Key);

            foreach (var (position, block) in group)
                chunk.SetVoxel(Split(position).Voxel, block);

            _playerConnectionManager.BroadcastToAll(new PartialChunkEditsSync
            {
                ChunkCoord = group.Key,
                ChunkEditList = [.. group.GroupBy(voxel => voxel.Block).Select(layer => new ChunkEdit { VoxelIndex = layer.Key, VoxelCoordList = [.. layer.Select(voxel => Split(voxel.Position).Voxel)] })]
            });
        }

        Revision++;

        lock (_editsLock)
            foreach (var (position, block) in voxels)
                _edits[position] = block;

        if (worldInfo.IsPersistent)
            WorldStore.SaveVoxelEdits(worldInfo.Id, voxels);
    }

    public void SetVoxelUnsaved(Vector3Int worldPosition, byte blockType)
    {
        var (chunkPosition, voxelPosition) = Split(worldPosition);
        var chunk = GetOrCreateChunk(chunkPosition);
        var oldBlockType = chunk.GetVoxel(voxelPosition);

        chunk.SetVoxel(voxelPosition, blockType);
        _playerConnectionManager.BroadcastToAll(GetPartialChunkEditSync(chunkPosition, voxelPosition, oldBlockType, blockType));
    }

    public byte GetVoxel(Vector3Int worldPosition)
    {
        var (chunkPosition, voxelPosition) = Split(worldPosition);
        return GetVoxel(chunkPosition, voxelPosition);
    }

    private static (Vector3Int Chunk, Vector3Int Voxel) Split(Vector3Int world)
    {
        var chunk = new Vector3Int(FloorDiv(world.X), FloorDiv(world.Y), FloorDiv(world.Z));
        return (chunk, new Vector3Int(world.X - chunk.X * ChunkSize, world.Y - chunk.Y * ChunkSize, world.Z - chunk.Z * ChunkSize));

        static int FloorDiv(int value) => (int)Math.Floor(value / (double)ChunkSize);
    }

    public void LoadSavedEdits()
    {
        if (!worldInfo.HasSavedState)
            return;

        var edits = WorldStore.LoadVoxelEdits(worldInfo.Id);

        lock (_editsLock)
        {
            foreach (var (x, y, z, block) in edits)
            {
                if (x < 0 || y < 0 || z < 0)
                    continue;

                var world = new Vector3Int(x, y, z);
                var chunkPosition = new Vector3Int(world.X / ChunkSize, world.Y / ChunkSize, world.Z / ChunkSize);

                if (!_chunks.TryGetValue(chunkPosition, out var chunk))
                    continue;

                chunk.SetVoxel(new Vector3Int(world.X % ChunkSize, world.Y % ChunkSize, world.Z % ChunkSize), block);
                _edits[world] = block;
            }
        }

        Console.WriteLine($"[World] Applied {_edits.Count} saved voxel edits");
    }

    private void RecordEdit(Vector3Int chunkPosition, Vector3Int voxelPosition, byte blockType)
    {
        var world = new Vector3Int(
            chunkPosition.X * ChunkSize + voxelPosition.X,
            chunkPosition.Y * ChunkSize + voxelPosition.Y,
            chunkPosition.Z * ChunkSize + voxelPosition.Z);

        lock (_editsLock)
            _edits[world] = blockType;

        if (worldInfo.IsPersistent)
            WorldStore.SaveVoxelEdit(worldInfo.Id, world.X, world.Y, world.Z, blockType);
    }

    public static PartialChunkEditsSync GetPartialChunkEditSync(Vector3Int chunkPosition, Vector3Int voxelPosition, byte oldBlockType, byte newBlockType)
    {
        return new PartialChunkEditsSync
        {
            ChunkCoord = chunkPosition,
            ChunkEditList =
            [
                new ChunkEdit
                {
                    VoxelIndex = newBlockType,
                    VoxelCoordList =
                    [
                        voxelPosition
                    ]
                }
            ]
        };
    }

    public IEnumerable<WorldChunk> GetLoadedChunks() => _chunks.Values;

    public void GenerateInitialChunks()
    {
    }

    public void ClearAll()
    {
        _chunks.Clear();
    }

    public bool HasEdit(Vector3Int worldPosition)
    {
        lock (_editsLock)
            return _edits.ContainsKey(worldPosition);
    }

    public ChunkSync GetChunkSyncData(Vector3Int chunkPosition)
    {
        if (!TryGetChunk(chunkPosition, out var chunk))
            throw new InvalidOperationException($"Chunk at {chunkPosition} not loaded");

        var voxelData = chunk.GetVoxelData();

        const int chunkSize = 32;
        const int layerSize = chunkSize * chunkSize;
        const int layersToSync = chunkSize;

        int dataSize = layerSize * layersToSync;

        var syncData = new byte[dataSize + 1];
        var syncMeta = new byte[dataSize + 1];

        for (int i = 0; i < dataSize; i++)
        {
            syncData[1 + i] = voxelData[i];
        }

        Array.Fill<byte>(syncMeta, 0x00);

        if (Environment.GetEnvironmentVariable("SKYSAGA_DATA2_UNIFORM") is { Length: > 0 } uniformHex
            && byte.TryParse(uniformHex, System.Globalization.NumberStyles.HexNumber, null, out var uniformValue))
        {
            syncMeta = [0x03, uniformValue];
        }

        return new ChunkSync
        {
            Coords = new Vector3Int(chunkPosition.X, chunkPosition.Y, chunkPosition.Z),
            Data1 = syncData,

            Data2 = syncMeta,
        };
    }

    public IEnumerable<ChunkSync> GetAllChunkSyncData()
    {
        foreach (var chunk in _chunks.Values)
        {
            yield return GetChunkSyncData(chunk.Position);
        }
    }
}
