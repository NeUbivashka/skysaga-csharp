using System.Linq;

namespace SkySaga.Game.Components;

public class ClientBlueprintCreatorComponent : Component
{
    private const uint CountMax = 0x8000;
    private const uint FailureTypeMax = 3;
    private const uint BoundsXMax = 0x400;
    private const uint BoundsYMax = 0xE0;
    private const uint BoundsZMax = 0x400;

    public int ScannedRevision { get; set; }
    public DateTime NextScanUtc { get; set; }

    public string BlueprintName { get; set => SetIfChanged(ref field, value); } = "";
    public IReadOnlyList<Guid> BlueprintPhotoUuidList { get; set => SetIfChanged(ref field, value); } = [];
    public IReadOnlyList<uint> BlueprintTagList { get; set => SetIfChanged(ref field, value); } = [];
    public bool AllowGenericProps { get; set => SetIfChanged(ref field, value); }

    public uint BlueprintNumVoxels { get; set => SetIfChanged(ref field, value); }
    public uint BlueprintNumVoxelTypes { get; set => SetIfChanged(ref field, value); }
    public uint BlueprintNumProps { get; set => SetIfChanged(ref field, value); }
    public uint BlueprintNumPropTypes { get; set => SetIfChanged(ref field, value); }
    public uint BlueprintNumPropVoxels { get; set => SetIfChanged(ref field, value); }

    public Vector3Int BlueprintBoundingBoxMin { get; set => SetIfChanged(ref field, value); }
    public Vector3Int BlueprintBoundingBoxMax { get; set => SetIfChanged(ref field, value); }
    public bool BlueprintBoundingBoxValid { get; set => SetIfChanged(ref field, value); }
    public Vector3Int BlueprintOrigin { get; set => SetIfChanged(ref field, value); }

    public uint BlueprintCostSubmission { get; set => SetIfChanged(ref field, value); }
    public uint BlueprintCostRetail { get; set => SetIfChanged(ref field, value); }
    public uint BlueprintCostCommission { get; set => SetIfChanged(ref field, value); }

    public Guid? BlueprintUuid { get; set => SetIfChanged(ref field, value); }

    public uint FailureType { get; set => SetIfChanged(ref field, value); }
    public uint BlueprintSubmissionFailureCount { get; set => SetIfChanged(ref field, value); }
    public uint BlueprintDestructionFailureCount { get; set => SetIfChanged(ref field, value); }

    public void Show(BlueprintCapture capture)
    {
        BlueprintNumVoxels = (uint)capture.VoxelCount;
        BlueprintNumVoxelTypes = (uint)capture.Source.Voxels.Count;
        BlueprintNumProps = (uint)capture.PropCount;
        BlueprintNumPropTypes = (uint)capture.Source.Props.Count;
        BlueprintNumPropVoxels = (uint)capture.PropVoxelCount;
        BlueprintBoundingBoxMin = capture.Min;
        BlueprintBoundingBoxMax = capture.Max;
        BlueprintBoundingBoxValid = capture.IsValid;
        BlueprintOrigin = capture.Origin;
        BlueprintCostRetail = (uint)capture.RetailCost;
        BlueprintCostSubmission = (uint)BlueprintRules.SubmissionCost(capture.RetailCost);
        BlueprintCostCommission = (uint)BlueprintRules.Commission(capture.RetailCost);
    }

    public override bool TrySync(string parameterName, BitStream bitStream)
    {
        switch (parameterName.ToLowerInvariant())
        {
            case "blueprintname":
                bitStream.WriteString(BlueprintName);
                return true;

            case "blueprintphotouuidlist":
                BlueprintRecord.WritePhotos(bitStream, BlueprintPhotoUuidList);
                return true;

            case "blueprinttaglist":
                BlueprintRecord.WriteTags(bitStream, BlueprintTagList);
                return true;

            case "allowgenericprops":
                bitStream.Write(AllowGenericProps);
                return true;

            case "blueprintnumvoxels":
                return Count(bitStream, BlueprintNumVoxels);

            case "blueprintnumvoxeltypes":
                return Count(bitStream, BlueprintNumVoxelTypes);

            case "blueprintnumprops":
                return Count(bitStream, BlueprintNumProps);

            case "blueprintnumproptypes":
                return Count(bitStream, BlueprintNumPropTypes);

            case "blueprintnumpropvoxels":
                return Count(bitStream, BlueprintNumPropVoxels);

            case "blueprintboundingboxmin":
                BlueprintRecord.WriteOffset(bitStream, BlueprintBoundingBoxMin);
                return true;

            case "blueprintboundingboxmax":
                BlueprintRecord.WriteOffset(bitStream, BlueprintBoundingBoxMax);
                return true;

            case "blueprintboundingboxvalid":
                bitStream.Write(BlueprintBoundingBoxValid);
                return true;

            case "blueprintorigin":
                BlueprintRecord.WriteOffset(bitStream, BlueprintOrigin);
                return true;

            case "blueprintcostsubmission":
                bitStream.WriteFullWidthUInt32(BlueprintCostSubmission);
                return true;

            case "blueprintcostretail":
                bitStream.WriteFullWidthUInt32(BlueprintCostRetail);
                return true;

            case "blueprintcostcommission":
                bitStream.WriteFullWidthUInt32(BlueprintCostCommission);
                return true;

            case "blueprintuuid":
                bitStream.WriteClientUuid(BlueprintUuid);
                return true;

            case "blueprintsubmissionfailurecount":
                bitStream.WriteFullWidthUInt32(BlueprintSubmissionFailureCount);
                return true;

            case "blueprintdestructionfailurecount":
                bitStream.WriteFullWidthUInt32(BlueprintDestructionFailureCount);
                return true;

            case "buildableboundsmin":
                return Bounds(bitStream, BlueprintGeometry.BuildableMin);

            case "buildableboundsmax":
                return Bounds(bitStream, BlueprintGeometry.BuildableMax);

            case "failuretype":
                bitStream.WriteRanged(FailureType, FailureTypeMax);
                return true;

            default:
                return false;
        }
    }

    private static bool Count(BitStream bitStream, uint value)
    {
        bitStream.WriteRanged(Math.Min(value, CountMax), CountMax);
        return true;
    }

    private static bool Bounds(BitStream bitStream, Vector3Int value)
    {
        bitStream.WriteRanged((uint)value.X, BoundsXMax);
        bitStream.WriteRanged((uint)value.Y, BoundsYMax);
        bitStream.WriteRanged((uint)value.Z, BoundsZMax);
        return true;
    }
}
