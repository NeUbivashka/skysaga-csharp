using System.Linq;

namespace SkySaga.Game.Managers.World;

public sealed record BlueprintCapture(
    BlueprintSource Source,
    bool IsValid,
    Vector3Int Min,
    Vector3Int Max,
    int VoxelCount,
    int PropCount,
    int PropVoxelCount,
    int RetailCost)
{
    private const byte FirstReservedVoxel = 0xFD;

    public Vector3Int Size => IsValid ? Max - Min : new Vector3Int(0, 0, 0);

    public Vector3Int Origin => IsValid ? Min + BlueprintGeometry.OriginOf(Size) : new Vector3Int(0, 0, 0);

    public static BlueprintCapture Of(IWorldManager world)
    {
        var props = world.DeviceFootprints().Where(prop => prop.Cells.All(BlueprintGeometry.IsBuildable)).ToList();
        var entityCells = world.DeviceFootprints().SelectMany(prop => prop.Cells).ToHashSet();
        List<(Vector3Int Position, byte Type)> voxels = [];

        for (var y = BlueprintGeometry.BuildableMin.Y; y < BlueprintGeometry.BuildableMax.Y; y++)
            for (var z = BlueprintGeometry.BuildableMin.Z; z < BlueprintGeometry.BuildableMax.Z; z++)
                for (var x = BlueprintGeometry.BuildableMin.X; x < BlueprintGeometry.BuildableMax.X; x++)
                {
                    var position = new Vector3Int(x, y, z);
                    var type = world.ChunkManager.GetVoxel(position);

                    if (type != WorldChunk.Air && type < FirstReservedVoxel && !entityCells.Contains(position) && BlockCrcMapping.GetItemCrc(type) is not null)
                        voxels.Add((position, type));
                }

        var cells = voxels.Select(voxel => voxel.Position).Concat(props.SelectMany(prop => prop.Cells)).ToList();

        if (cells.Count == 0)
            return new BlueprintCapture(BlueprintSource.Empty, false, new Vector3Int(0, 0, 0), new Vector3Int(0, 0, 0), 0, 0, 0, BlueprintRules.RetailCost(0, 0, 0));

        var min = new Vector3Int(cells.Min(cell => cell.X), cells.Min(cell => cell.Y), cells.Min(cell => cell.Z));
        var max = new Vector3Int(cells.Max(cell => cell.X) + 1, cells.Max(cell => cell.Y) + 1, cells.Max(cell => cell.Z) + 1);
        var size = max - min;

        var source = new BlueprintSource
        {
            Voxels = [.. voxels.GroupBy(voxel => voxel.Type).OrderBy(group => group.Key)
                .Select(group => new BlueprintSource.VoxelLayer(group.Key, [.. group.Select(voxel => BlueprintGeometry.Pack(voxel.Position - min))]))],
            Props = [.. props.GroupBy(prop => (prop.Device.ItemCrc, string.Join(',', prop.Device.Materials)))
                .Select(group => new BlueprintSource.PropLayer(group.Key.ItemCrc, group.First().Device.Materials, [.. group.Select(prop => PlacementOf(prop, min))]))]
        };

        var voxelValue = source.Voxels.Sum(layer => ValueOf(BlockCrcMapping.GetItemCrc(layer.Type)) * layer.Positions.Count);
        var propValue = source.Props.Sum(layer => ValueOf(layer.ItemCrc) * layer.Placements.Count);

        return new BlueprintCapture(source, true, min, max, voxels.Count, props.Count, props.Sum(prop => prop.Cells.Count),
            BlueprintRules.RetailCost(voxelValue, propValue, (long)size.X * size.Y * size.Z));
    }

    private static BlueprintSource.Placement PlacementOf(DeviceFootprint prop, Vector3Int min)
        => new(BlueprintGeometry.Pack(prop.Cell - min), BlueprintGeometry.DirectionOf(prop.YawDegrees), prop.AgainstWall ? prop.Device.Face : BlueprintSource.NoFace,
            prop.Position.X - min.X, prop.Position.Y - min.Y, prop.Position.Z - min.Z,
            prop.Device.X - min.X, prop.Device.Y - min.Y, prop.Device.Z - min.Z, prop.Device.Yaw, prop.Device.Face);

    private static long ValueOf(uint? itemCrc) => itemCrc is { } crc && ItemValueTable.TryGet(crc, out var value) ? value.Value : 0;
}

public sealed record DeviceFootprint(WorldManager.PlacedDevice Device, Vector3 Position, float YawDegrees, bool AgainstWall, Vector3Int Cell, IReadOnlyCollection<Vector3Int> Cells);
