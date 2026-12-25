namespace SkySaga.Game;

public static class BlueprintGeometry
{
    private const uint StudioMapSize = 4;
    private const int MapSizeX = 320;
    private const int MapSizeZ = 320;
    private const int MapSizeShift = 26;
    private const uint PositionMask = (1u << MapSizeShift) - 1;

    public static readonly Vector3Int BuildableMin = new(136, 80, 143);
    public static readonly Vector3Int BuildableMax = new(183, 160, 186);

    public static bool IsBuildable(Vector3Int voxel)
        => voxel.X >= BuildableMin.X && voxel.Y >= BuildableMin.Y && voxel.Z >= BuildableMin.Z
            && voxel.X < BuildableMax.X && voxel.Y < BuildableMax.Y && voxel.Z < BuildableMax.Z;

    public static uint Pack(Vector3Int position)
        => (uint)((MapSizeZ * position.Y + position.Z) * MapSizeX + position.X) & PositionMask | StudioMapSize << MapSizeShift;

    public static Vector3Int Unpack(uint packed)
    {
        var index = (int)(packed & PositionMask);
        return new Vector3Int(index % MapSizeX, index / MapSizeX / MapSizeZ, index / MapSizeX % MapSizeZ);
    }

    public static Vector3Int OriginOf(Vector3Int size) => new(size.X / 2, 0, -1);

    public static int QuartersOf(float projectorYaw) => (((int)MathF.Round(projectorYaw / 90f) + 2) % 4 + 4) % 4;

    public static float Turn(float yaw, int quarters)
    {
        var turned = (yaw + quarters * 90f) % 360f;
        return turned > 180f ? turned - 360f : turned <= -180f ? turned + 360f : turned;
    }

    public static Vector3 Rotate(Vector3 value, int quarters) => quarters switch
    {
        1 => new(value.Z, value.Y, -value.X),
        2 => new(-value.X, value.Y, -value.Z),
        3 => new(-value.Z, value.Y, value.X),
        _ => value
    };

    public static Vector3Int Rotate(Vector3Int value, int quarters) => quarters switch
    {
        1 => new(value.Z, value.Y, -value.X),
        2 => new(-value.X, value.Y, -value.Z),
        3 => new(-value.Z, value.Y, value.X),
        _ => value
    };

    public static byte DirectionOf(float yawDegrees)
        => (((int)MathF.Round(yawDegrees / 90f) % 4 + 4) % 4) switch
        {
            0 => 1,
            1 => 2,
            2 => 3,
            _ => 0
        };
}
