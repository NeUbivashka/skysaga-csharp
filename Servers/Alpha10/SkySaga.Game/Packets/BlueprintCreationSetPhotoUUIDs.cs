namespace SkySaga.Game.Packets;

public static class BlueprintCreationSetPhotoUUIDs
{
    public static bool Handle(PlayerConnection connection, BitStream bitStream)
    {
        if (!bitStream.ReadFullWidthUInt32(out var creatorId) || !PublishSettings.TryReadPhotos(bitStream, out var photos))
            return false;

        BlueprintStudios.SetPhotos(connection, creatorId, photos);

        return true;
    }
}
