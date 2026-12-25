using System.Linq;

namespace SkySaga.Game.Components;

public sealed record RewardStack(InventoryItemRef Item, uint Quantity);

public enum DelayedRewardKind : uint
{
    BuildOff,
    Other
}

public sealed record DelayedReward(RewardStack[][] Prizes, string MailTitle, string MailBody, DelayedRewardKind Kind);

public class PvpInventoryComponent : Component
{
    private const uint RewardListEscape = 10;
    private const uint PrizeListEscape = 10;
    private const uint StackListEscape = 8;
    private const uint ModifierListEscape = 8;

    public DelayedReward[] DelayedRewardsList { get; set => SetIfChanged(ref field, value); } = [];

    public override bool TrySync(string parameterName, BitStream bitStream)
    {
        if (!parameterName.Equals(nameof(DelayedRewardsList), StringComparison.OrdinalIgnoreCase))
            return false;

        bitStream.WriteEscapedCount((uint)DelayedRewardsList.Length, RewardListEscape);

        foreach (var reward in DelayedRewardsList)
        {
            bitStream.WriteEscapedCount((uint)reward.Prizes.Length, PrizeListEscape);

            foreach (var stacks in reward.Prizes)
            {
                bitStream.WriteEscapedCount((uint)stacks.Length, StackListEscape);

                foreach (var stack in stacks)
                {
                    stack.Item.Encode(bitStream);
                    bitStream.WriteFullWidthUInt32(stack.Quantity);
                    bitStream.Write((byte)0);
                    bitStream.WriteEscapedCount(0, ModifierListEscape);
                }
            }

            InventoryItemRef.WriteOptionalUInt32(bitStream, Util.ComputeCrc32(reward.MailTitle));
            InventoryItemRef.WriteOptionalUInt32(bitStream, Util.ComputeCrc32(reward.MailBody));
            bitStream.WriteRanged((uint)reward.Kind, 1);
        }

        return true;
    }
}
