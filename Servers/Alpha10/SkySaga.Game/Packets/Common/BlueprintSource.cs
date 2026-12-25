using System.IO.Compression;
using System.Linq;

namespace SkySaga.Game.Packets;

public sealed class BlueprintSource
{
    private const uint SectionCountMax = 0x200;
    private const uint InnerCountMax = 0x8000;
    private const uint DirectionMax = 4;
    private const uint FaceMax = 7;

    public const byte NoFace = 6;

    public static readonly BlueprintSource Empty = new();

    public sealed record VoxelLayer(byte Type, List<uint> Positions);

    public sealed record Placement(uint Position, byte Direction, byte AttachedFace, float X, float Y, float Z, int AnchorX, int AnchorY, int AnchorZ, float Yaw, byte Face);

    public sealed record PropLayer(uint ItemCrc, uint?[] Materials, List<Placement> Placements);

    public List<VoxelLayer> Voxels { get; set; } = [];

    public List<PropLayer> Props { get; set; } = [];

    public void Encode(BitStream bitStream)
    {
        bitStream.WriteEscapedCount((uint)Voxels.Count, SectionCountMax);

        foreach (var layer in Voxels)
        {
            bitStream.WriteBits([layer.Type], 8, true);
            bitStream.WriteEscapedCount((uint)layer.Positions.Count, InnerCountMax);

            foreach (var position in layer.Positions)
                bitStream.WriteFullWidthUInt32(position);
        }

        bitStream.WriteEscapedCount((uint)Props.Count, SectionCountMax);

        foreach (var layer in Props)
        {
            new InventoryItemRef { Kind = ItemTable.IndexOf(layer.ItemCrc), Amounts = [.. layer.Materials] }.Encode(bitStream);
            bitStream.WriteEscapedCount((uint)layer.Placements.Count, InnerCountMax);

            foreach (var placement in layer.Placements)
            {
                bitStream.WriteFullWidthUInt32(placement.Position);
                bitStream.WriteRanged(placement.Direction, DirectionMax);
                bitStream.WriteRanged(placement.AttachedFace, FaceMax);
            }
        }

        bitStream.Write(Props.Count > 0);
    }

    public byte[] ToBytes()
    {
        using var output = new MemoryStream();

        using (var gzip = new GZipStream(output, CompressionLevel.Optimal))
            JsonSerializer.Serialize(gzip, this);

        return output.ToArray();
    }

    public static BlueprintSource FromBytes(byte[] bytes)
    {
        using var gzip = new GZipStream(new MemoryStream(bytes), CompressionMode.Decompress);
        return JsonSerializer.Deserialize<BlueprintSource>(gzip) ?? Empty;
    }
}
