using SkySaga.Data.Entities;
using System.Linq;

namespace SkySaga.Game.Packets;

public class BlueprintRecord
{
    private const uint TypeCountMax = 0x200;
    private const uint CountMax = 0x8000;

    private const uint SizeXMax = 0x400;
    private const uint SizeYMax = 0xE0;
    private const uint SizeZMax = 0x400;

    public string? CreationName;
    public string? DisplayName;
    public string? AuthorName;

    public Guid? BlueprintUuid;
    public Guid? AuthorUuid;

    public uint VoxelTypeCount;
    public uint PropTypeCount;
    public uint VoxelCount;
    public uint PropCount;

    public Vector3Int Size;
    public Vector3Int Origin;

    public bool AllowGenericProps;

    public IReadOnlyList<Guid> PhotoUuids = [];
    public IReadOnlyList<uint> Tags = [];

    public uint Likes;
    public uint RetailCost;
    public uint SubmissionCost;
    public uint Commission;
    public uint TotalSales;
    public uint UnclaimedSales;
    public uint CreationTime;

    public bool FakeData;

    public static BlueprintRecord Of(Blueprint blueprint, string? authorName, int likes) => new()
    {
        CreationName = blueprint.Name,
        DisplayName = blueprint.Name,
        AuthorName = authorName,
        BlueprintUuid = blueprint.Id,
        AuthorUuid = blueprint.CreatorId,
        VoxelTypeCount = (uint)blueprint.VoxelTypeCount,
        PropTypeCount = (uint)blueprint.PropTypeCount,
        VoxelCount = (uint)blueprint.VoxelCount,
        PropCount = (uint)blueprint.PropCount,
        Size = new Vector3Int(blueprint.SizeX, blueprint.SizeY, blueprint.SizeZ),
        Origin = BlueprintGeometry.OriginOf(new Vector3Int(blueprint.SizeX, blueprint.SizeY, blueprint.SizeZ)),
        AllowGenericProps = blueprint.AllowGenericProps,
        PhotoUuids = blueprint.Photos,
        Tags = [.. blueprint.Tags.Select(tag => (uint)tag)],
        Likes = (uint)likes,
        RetailCost = (uint)blueprint.RetailCost,
        SubmissionCost = (uint)blueprint.SubmissionCost,
        Commission = (uint)blueprint.Commission,
        TotalSales = (uint)blueprint.Sales,
        UnclaimedSales = (uint)blueprint.UnclaimedSales,
        CreationTime = (uint)blueprint.CreatedAt.ToUnixTimeSeconds()
    };

    public void Encode(BitStream bitStream)
    {
        bitStream.WriteString(CreationName);
        bitStream.WriteString(DisplayName);
        bitStream.WriteString(AuthorName);

        bitStream.WriteClientUuid(BlueprintUuid);
        bitStream.WriteClientUuid(AuthorUuid);

        bitStream.WriteRanged(Math.Min(VoxelTypeCount, TypeCountMax), TypeCountMax);
        bitStream.WriteRanged(Math.Min(PropTypeCount, TypeCountMax), TypeCountMax);
        bitStream.WriteRanged(Math.Min(VoxelCount, CountMax), CountMax);
        bitStream.WriteRanged(Math.Min(PropCount, CountMax), CountMax);

        bitStream.WriteRanged((uint)Math.Clamp(Size.X, 0, (int)SizeXMax), SizeXMax);
        bitStream.WriteRanged((uint)Math.Clamp(Size.Y, 0, (int)SizeYMax), SizeYMax);
        bitStream.WriteRanged((uint)Math.Clamp(Size.Z, 0, (int)SizeZMax), SizeZMax);

        WriteOffset(bitStream, Origin);

        bitStream.Write(AllowGenericProps);

        WritePhotos(bitStream, PhotoUuids);
        WriteTags(bitStream, Tags);

        foreach (var value in new[] { Likes, RetailCost, SubmissionCost, Commission, TotalSales, UnclaimedSales, CreationTime })
            bitStream.WriteFullWidthUInt32(value);

        bitStream.Write(FakeData);
    }

    public static void WriteOffset(BitStream bitStream, Vector3Int value)
    {
        bitStream.WriteRanged((uint)Math.Clamp(value.X + (int)SizeXMax, 0, 2 * (int)SizeXMax), 2 * SizeXMax);
        bitStream.WriteRanged((uint)Math.Clamp(value.Y + (int)SizeYMax, 0, 2 * (int)SizeYMax), 2 * SizeYMax);
        bitStream.WriteRanged((uint)Math.Clamp(value.Z + (int)SizeZMax, 0, 2 * (int)SizeZMax), 2 * SizeZMax);
    }

    public static void WritePhotos(BitStream bitStream, IReadOnlyList<Guid> photos)
    {
        bitStream.WriteEscapedCount((uint)photos.Count, PublishSettings.MaxPhotos);

        foreach (var photo in photos)
            bitStream.WriteClientUuid(photo);
    }

    public static void WriteTags(BitStream bitStream, IReadOnlyList<uint> tags)
    {
        bitStream.WriteEscapedCount((uint)tags.Count, PublishSettings.MaxTags);

        foreach (var tag in tags)
            InventoryItemRef.WriteOptionalUInt32(bitStream, tag);
    }
}
