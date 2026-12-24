namespace SkySaga.Game.Components;

public record GroupMember(Guid Character, string Name);

public record LocalGroupMember(Guid Character, uint EntityId);

public record GroupInvite(Guid Id, Guid Group);

public class ClientGroupComponent : Component
{
    public const uint MaxMembers = 6;

    public Guid? GroupUuid { get; set => SetIfChanged(ref field, value); }

    public bool GroupIsActive { get; set => SetIfChanged(ref field, value); }

    public Guid? GroupLeaderUuid { get; set => SetIfChanged(ref field, value); }

    public GroupMember[] GroupMemberList { get; set => SetIfChanged(ref field, value); } = [];

    public LocalGroupMember[] GroupLocalCharacterUuidList { get; set => SetIfChanged(ref field, value); } = [];

    public Guid[] GroupOutgoingInvites { get; set => SetIfChanged(ref field, value); } = [];

    public GroupInvite[] GroupIncomingInvites { get; set => SetIfChanged(ref field, value); } = [];

    public override bool TrySync(string parameterName, BitStream bitStream)
    {
        switch (parameterName.ToLowerInvariant())
        {
            case "groupuuid":
                bitStream.WriteClientUuid(GroupUuid);
                return true;

            case "groupisactive":
                bitStream.Write(GroupIsActive);
                return true;

            case "groupleaderuuid":
                bitStream.WriteClientUuid(GroupLeaderUuid);
                return true;

            case "groupmemberlist":
                bitStream.WriteEscapedCount((uint)GroupMemberList.Length, MaxMembers);

                foreach (var member in GroupMemberList)
                {
                    bitStream.WriteClientUuid(member.Character);
                    bitStream.WriteString(member.Name);
                }

                return true;

            case "grouplocalcharacteruuidlist":
                bitStream.WriteEscapedCount((uint)GroupLocalCharacterUuidList.Length, MaxMembers);

                foreach (var member in GroupLocalCharacterUuidList)
                {
                    bitStream.WriteClientUuid(member.Character);
                    bitStream.WriteFullWidthUInt32(member.EntityId);
                }

                return true;

            case "groupoutgoinginvites":
                bitStream.WriteEscapedCount((uint)GroupOutgoingInvites.Length, MaxMembers);

                foreach (var recipient in GroupOutgoingInvites)
                    bitStream.WriteClientUuid(recipient);

                return true;

            case "groupincominginvites":
                bitStream.WriteEscapedCount((uint)GroupIncomingInvites.Length, MaxMembers);

                foreach (var invite in GroupIncomingInvites)
                {
                    bitStream.WriteClientUuid(invite.Id);
                    bitStream.WriteClientUuid(invite.Group);
                }

                return true;

            case "groupteleportdata":
                bitStream.WriteClientUuid(null);
                bitStream.WriteClientUuid(null);
                bitStream.WriteUInt64(0);
                return true;

            default:
                return false;
        }
    }
}
