namespace SkySaga.Game.Components;

public record ResourceKnowledge(uint Resource, IReadOnlyList<uint> Materials);

public class ClientKnowledgeComponent : Component
{
    private const uint ResourceListEscape = 0x1000;
    private const uint MaterialListEscape = 0x100;
    private const uint MaterialDetailListEscape = 0x40;

    public List<ResourceKnowledge> ResourceKnowledgeList { get; set => SetIfChanged(ref field, value); } = [];

    public override bool TrySync(string parameterName, BitStream bitStream)
    {
        if (!parameterName.Equals(nameof(ResourceKnowledgeList), StringComparison.OrdinalIgnoreCase))
            return false;

        bitStream.WriteEscapedCount((uint)ResourceKnowledgeList.Count, ResourceListEscape);

        foreach (var entry in ResourceKnowledgeList)
        {
            InventoryItemRef.WriteOptionalUInt32(bitStream, entry.Resource);
            bitStream.WriteEscapedCount((uint)entry.Materials.Count, MaterialListEscape);

            foreach (var material in entry.Materials)
            {
                InventoryItemRef.WriteOptionalUInt32(bitStream, material);
                bitStream.WriteEscapedCount(0, MaterialDetailListEscape);
                bitStream.Write0();
            }
        }

        return true;
    }
}
