namespace SkySaga.Game.Components;

public class BlueprintDataStoreComponent : Component
{
    private const byte DataReady = 6;
    private const byte DataStateMax = 7;
    private const string AssignedData = "BlueprintAssignedData";

    public BlueprintProject? Project { get; set; }

    public void DeliveryChanged() => Resend(AssignedData);

    public override bool TrySync(string parameterName, BitStream bitStream)
    {
        if (Project is null)
            return false;

        switch (parameterName.ToLowerInvariant())
        {
            case "blueprintuuid":
                bitStream.WriteClientUuid(Project.BlueprintId);
                return true;

            case "blueprintsourcedata":
                Project.Source.Encode(bitStream);
                return true;

            case "blueprintmetadata":
                Project.Record.Encode(bitStream);
                return true;

            case "blueprintassigneddata":
                Project.EncodeAssigned(bitStream);
                return true;

            case "placementdatastate":
                bitStream.WriteRanged(DataReady, DataStateMax);
                return true;

            default:
                return false;
        }
    }
}
