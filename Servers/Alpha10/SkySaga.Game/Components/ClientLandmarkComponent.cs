using System.Linq;

namespace SkySaga.Game.Components;

public enum LandmarkType : uint
{
    Island,
    Primary,
    Secondary,
    Other,
    Hidden
}

public class ClientLandmarkComponent : Component
{
    private const uint TypeMax = 5;
    private const uint DiscoveredByListEscape = 8;
    private const uint BiomeThemeCount = 17;
    private const uint CreatureSetCount = 46;

    public LandmarkType LandmarkType { get; set => SetIfChanged(ref field, value); }

    public int[] DiscoveredByList { get; private set => SetIfChanged(ref field, value); } = [];

    public bool IsNested { get; set => SetIfChanged(ref field, value); }

    public bool IsDiscoverable { get; set => SetIfChanged(ref field, value); } = true;

    public string? LandmarkName { get; set => SetIfChanged(ref field, value); }

    public uint LandmarkData { get; set => SetIfChanged(ref field, value); }

    public uint NumberOfTimesDiscovered { get; set => SetIfChanged(ref field, value); }

    public bool Discover(int entityId)
    {
        if (DiscoveredByList.Contains(entityId))
            return false;

        DiscoveredByList = [.. DiscoveredByList, entityId];
        return true;
    }

    public override bool TrySync(string parameterName, BitStream bitStream)
    {
        switch (parameterName.ToLowerInvariant())
        {
            case "landmarktype":
                bitStream.WriteRanged((uint)LandmarkType, TypeMax);
                return true;

            case "bannertheme":
                bitStream.WriteRanged(0, TypeMax);
                return true;

            case "discoveredbylist":
                bitStream.WriteEscapedCount((uint)DiscoveredByList.Length, DiscoveredByListEscape);

                foreach (var entity in DiscoveredByList)
                    bitStream.WriteFullWidthUInt32((uint)entity);

                return true;

            case "landmarkname":
                bitStream.WriteString(LandmarkName);
                return true;

            case "theme":
                bitStream.WriteRangedIndex(0, BiomeThemeCount);
                return true;

            case "creatureset":
                bitStream.WriteRangedIndex(0, CreatureSetCount);
                return true;

            case "isnested":
                bitStream.Write(IsNested);
                return true;

            case "isdiscoverable":
                bitStream.Write(IsDiscoverable);
                return true;

            case "landmarkdata":
                bitStream.WriteRangedIndex(LandmarkData, AdventureQuestTable.SharedLandmarkCount + 1);
                return true;

            case "numberoftimesdiscovered":
                bitStream.WriteFullWidthUInt32(NumberOfTimesDiscovered);
                return true;

            default:
                return false;
        }
    }
}
