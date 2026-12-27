namespace SkySaga.Game.Components;

public readonly record struct LinkedVoxel(Vector3Int Offset, byte VoxelType);

public class ClientVoxelLinkComponent : Component
{
    private bool _hadVoxels;

    public List<LinkedVoxel> Voxels
    {
        get;
        set
        {
            _hadVoxels |= value.Count > 0;
            SetIfChanged(ref field, value);
        }
    } = [];

    public byte? VoxelType { get; set; }

    public IEnumerable<(Vector3Int Position, byte VoxelType)> GetWorldVoxels(Vector3 origin, float yawDegrees)
    {
        foreach (var voxel in Voxels)
            yield return (WorldCell(origin, yawDegrees, voxel.Offset), voxel.VoxelType);
    }

    public static Vector3Int WorldCell(Vector3 origin, float yawDegrees, Vector3Int offset)
    {
        var (sin, cos) = MathF.SinCos(yawDegrees * MathF.PI / 180f);
        var originVoxel = new Vector3Int(
            (int)MathF.Floor(origin.X + AnchorShift * (sin + cos)),
            (int)MathF.Floor(origin.Y),
            (int)MathF.Floor(origin.Z + AnchorShift * (cos - sin)));
        var (x, z) = (offset.X, offset.Z);

        if (QuarterTurns(yawDegrees) is not int quarterTurns)
            return originVoxel + new Vector3Int(0, offset.Y, 0);

        for (int i = 0; i < quarterTurns; i++)
            (x, z) = (z, -x);

        return originVoxel + new Vector3Int(x, offset.Y, z);
    }

    private static int? QuarterTurns(float yawDegrees)
    {
        var yaw = yawDegrees % 360f;
        yaw = yaw > 180f ? yaw - 360f : yaw <= -180f ? yaw + 360f : yaw;

        return MathF.Abs(yaw) < QuarterTolerance ? 0
            : MathF.Abs(yaw - 90f) < QuarterTolerance ? 1
            : MathF.Abs(MathF.Abs(yaw) - 180f) < QuarterTolerance ? 2
            : MathF.Abs(yaw + 90f) < QuarterTolerance ? 3
            : null;
    }

    private const float AnchorShift = 0.25f;
    private const float QuarterTolerance = 0.1f;
    private const uint VoxelCountEscape = 200;
    private const int OffsetMin = -15;
    private const uint OffsetRange = 30;

    public override bool TrySync(string parameterName, BitStream bitStream)
    {
        if (!parameterName.Equals("voxels", StringComparison.OrdinalIgnoreCase) || !_hadVoxels)
            return false;

        bitStream.WriteEscapedCount((uint)Voxels.Count, VoxelCountEscape);

        foreach (var voxel in Voxels)
        {
            bitStream.WriteRanged((uint)(voxel.Offset.X - OffsetMin), OffsetRange);
            bitStream.WriteRanged((uint)(voxel.Offset.Y - OffsetMin), OffsetRange);
            bitStream.WriteRanged((uint)(voxel.Offset.Z - OffsetMin), OffsetRange);
            bitStream.Write(voxel.VoxelType);
        }

        return true;
    }
}
