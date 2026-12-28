using System.Linq;
using SkySaga.Data;
using SkySaga.Data.Entities;
using SkySaga.Game.Database;

namespace SkySaga.Game;

public static class TutorialBlueprint
{
    private const string Name = "Simple Castle Entrance";
    private const string ProjectorName = "BlueprintConstructor_ftue";
    private const byte WhiteStone = 9;
    private const int PillarWidth = 4;
    private const int OpeningHeight = 5;
    private const int ButtressColumn = 2;
    private const int ButtressHeight = 4;
    private const int MerlonStep = 4;

    private static readonly Vector3Int Size = new(15, 9, 4);
    private static readonly Guid Id = new("5c0a10de-0000-4000-8000-0000000000e1");
    private static readonly uint ProjectorCrc = Util.ComputeCrc32(ProjectorName);

    public static bool IsProjector(Entity entity) => entity.Name == ProjectorName;

    public static Guid? NewProjector(uint itemCrc) => itemCrc == ProjectorCrc ? BlueprintProject.Create(Id) : null;

    public static void Ensure()
    {
        var cells = Cells().ToList();
        var origin = BlueprintGeometry.OriginOf(Size);
        var source = new BlueprintSource { Voxels = [new BlueprintSource.VoxelLayer(WhiteStone, [.. cells.Select(BlueprintGeometry.Pack)])] };

        BlueprintStore.Ensure(new Blueprint
        {
            Id = Id,
            CreatorId = DemoIsland.CharacterId,
            Name = Name,
            VoxelTypeCount = 1,
            VoxelCount = cells.Count,
            SizeX = Size.X,
            SizeY = Size.Y,
            SizeZ = Size.Z,
            OriginX = origin.X,
            OriginY = origin.Y,
            OriginZ = origin.Z,
            CreatedAt = new DateTimeOffset(2017, 2, 9, 12, 0, 0, TimeSpan.Zero),
            Source = source.ToBytes()
        });
    }

    private static IEnumerable<Vector3Int> Cells()
    {
        for (var y = 0; y < Size.Y; y++)
            for (var z = 0; z < Size.Z; z++)
                for (var x = 0; x < Size.X; x++)
                {
                    var fromSide = Math.Min(x, Size.X - 1 - x);
                    var isButtress = z == 0 || z == Size.Z - 1;

                    var isSolid = isButtress ? fromSide == ButtressColumn && y < ButtressHeight
                        : y == Size.Y - 1 ? x % MerlonStep != MerlonStep - 1
                        : fromSide < PillarWidth || y >= OpeningHeight;

                    if (isSolid)
                        yield return new Vector3Int(x, y, z);
                }
    }
}
