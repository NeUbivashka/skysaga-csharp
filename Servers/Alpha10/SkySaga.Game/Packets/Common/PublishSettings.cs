namespace SkySaga.Game.Packets;

public sealed record PublishSettings(IReadOnlyList<uint> Tags, IReadOnlyList<Guid> Photos, int Activity, string Name)
{
    public const int MaxTags = 3;
    public const int MaxPhotos = 5;
    public const int MaxActivity = 4;

    public static readonly PublishSettings Empty = new([], [], 0, "");

    public static bool TryRead(BitStream bitStream, [NotNullWhen(true)] out PublishSettings? settings)
    {
        settings = null;

        if (!bitStream.ReadEscapedCount(MaxTags, out var tagCount) || tagCount > MaxTags)
            return false;

        List<uint> tags = [];

        for (var i = 0; i < tagCount; i++)
        {
            if (!InventoryItemRef.ReadOptionalUInt32(bitStream, out var tag))
                return false;

            if (tag is { } crc)
                tags.Add(crc);
        }

        if (!bitStream.ReadEscapedCount(MaxPhotos, out var photoCount) || photoCount > MaxPhotos)
            return false;

        List<Guid> photos = [];

        for (var i = 0; i < photoCount; i++)
        {
            if (!bitStream.ReadClientUuid(out var photo))
                return false;

            if (photo is { } id)
                photos.Add(id);
        }

        if (!bitStream.ReadInt32(MaxActivity, out var activity) || activity > MaxActivity)
            return false;

        settings = new PublishSettings(tags, photos, activity, bitStream.ReadString());
        return true;
    }

    public void Write(BitStream bitStream)
    {
        bitStream.WriteEscapedCount((uint)Tags.Count, MaxTags);

        foreach (var tag in Tags)
            InventoryItemRef.WriteOptionalUInt32(bitStream, tag);

        bitStream.WriteEscapedCount((uint)Photos.Count, MaxPhotos);

        foreach (var photo in Photos)
            bitStream.WriteClientUuid(photo);

        bitStream.WriteRanged((uint)Activity, MaxActivity);
        bitStream.WriteString(Name);
    }
}