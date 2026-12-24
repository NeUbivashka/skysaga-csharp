namespace SkySaga.Game.Packets;

public class PlayFullScreenVideo : ISerializablePacket
{
    private const uint VideoCount = 4;

    private static readonly string[] Names = ["", "CGIntro_Video1", "CGIntro_Video2", "GCIntro_StoryTextVideo"];

    public static string? Name(BitStream bitStream)
        => bitStream.ReadInt32(VideoCount - 1, out var index) && index > 0 && index < Names.Length ? Names[index] : null;

    public const uint CGIntroVideo1 = 1;
    public const uint CGIntroVideo2 = 2;
    public const uint GCIntroStoryTextVideo = 3;

    public uint VideoIndex;

    public uint Unknown;

    public BitStream Serialize()
    {
        var bitStream = new BitStream();

        bitStream.WritePacketId(PacketId.PlayFullScreenVideo);

        bitStream.WriteRangedIndex(VideoIndex, VideoCount);

        var unknownBytes = BitConverter.GetBytes(Unknown);

        Array.Reverse(unknownBytes);

        bitStream.WriteBits(unknownBytes, 32, true);

        return bitStream;
    }
}
