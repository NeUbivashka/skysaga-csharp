using System.Linq;

namespace SkySaga.Game.Components;

public enum PvPFlagEvent : uint
{
    Dropped,
    Taken,
    Returned,
    Captured
}

public readonly record struct TeamFlagData(int Flag, int Carrier, int WorldFlag, PvPFlagEvent LastEvent);

public class ClientCtfComponent : Component
{
    private const uint TeamCount = 2;
    private const uint EventMax = 5;
    private const uint SecondsMax = 0x5A;

    public TeamFlagData[] TeamFlagData
    {
        get;
        set
        {
            if (!field.SequenceEqual(value))
                SetIfChanged(ref field, value);
        }
    } = new TeamFlagData[TeamCount];

    public byte FlagResetOnGroundTime { get; set => SetIfChanged(ref field, value); }

    public byte FlagResetOnCaptureTime { get; set => SetIfChanged(ref field, value); }

    public override bool TrySync(string parameterName, BitStream bitStream)
    {
        switch (parameterName.ToLowerInvariant())
        {
            case "teamflagdata":
                bitStream.WriteEscapedCount(TeamCount, TeamCount);

                foreach (var flag in TeamFlagData)
                {
                    bitStream.WriteFullWidthUInt32((uint)flag.Flag);
                    bitStream.WriteFullWidthUInt32((uint)flag.Carrier);
                    bitStream.WriteFullWidthUInt32((uint)flag.WorldFlag);
                    bitStream.WriteRanged((uint)flag.LastEvent, EventMax);
                }

                return true;

            case "flagresetongroundtime":
                bitStream.WriteRanged(Math.Min(FlagResetOnGroundTime, SecondsMax), SecondsMax);
                return true;

            case "flagresetoncapturetime":
                bitStream.WriteRanged(Math.Min(FlagResetOnCaptureTime, SecondsMax), SecondsMax);
                return true;

            default:
                return false;
        }
    }
}