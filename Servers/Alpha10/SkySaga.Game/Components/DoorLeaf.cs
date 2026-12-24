using System.Linq;

namespace SkySaga.Game.Components;

public static class DoorLeaf
{
    public const byte EntityVoxel = 39;

    private const int DoubleSwing = 1;
    private const int Disappearing = 2;
    private const int Trapdoor = 3;

    public static IEnumerable<Vector3Int> Cells(DeviceInfo device, int doorType, bool open)
    {
        if (!open)
            return device.Cells;

        if (doorType == Disappearing)
            return [];

        if (doorType == Trapdoor)
            return device.Cells.Select(cell => SwingDown(device, cell));

        return doorType == DoubleSwing
            ? device.Cells.SelectMany(cell => OpenDouble(device, cell)).Distinct()
            : device.Cells.Select(cell => SwingAtMax(device, cell));
    }

    private static IEnumerable<Vector3Int> OpenDouble(DeviceInfo device, Vector3Int cell)
    {
        var width = device.MaxX - device.MinX;
        var fromMax = 2 * (device.MaxX - cell.X);

        if (fromMax <= width)
            yield return SwingAtMax(device, cell);

        if (fromMax >= width)
            yield return SwingAtMin(device, cell);
    }

    private static Vector3Int SwingDown(DeviceInfo device, Vector3Int cell)
        => new(cell.X, cell.Y - (cell.Z - device.MinZ), device.MinZ);

    private static Vector3Int SwingAtMax(DeviceInfo device, Vector3Int cell)
        => new(device.MaxX - (cell.Z - device.MaxZ), cell.Y, device.MaxZ + cell.X - device.MaxX);

    private static Vector3Int SwingAtMin(DeviceInfo device, Vector3Int cell)
        => new(device.MinX + cell.Z - device.MaxZ, cell.Y, device.MaxZ - (cell.X - device.MinX));
}
