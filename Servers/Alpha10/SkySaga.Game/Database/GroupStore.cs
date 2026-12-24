using System.Linq;
using Microsoft.EntityFrameworkCore;
using SkySaga.Data;
using SkySaga.Data.Entities;
using SkySaga.Game.Components;

namespace SkySaga.Game.Database;

public sealed record GroupView(Guid? Id, bool IsActive, Guid? Leader, GroupMember[] Members, Guid[] OutgoingInvites, GroupInvite[] IncomingInvites)
{
    public static readonly GroupView None = new(null, false, null, [], [], []);
}

public static class GroupStore
{
    private static PlayerGroup? GroupOf(SkySagaDbContext context, Guid characterId)
        => context.PlayerGroups.Include(g => g.Members).Include(g => g.Invites).SingleOrDefault(g => g.Members.Any(m => m.CharacterId == characterId));

    public static GroupView View(Guid characterId)
    {
        using var context = GameDatabase.Context();
        var incoming = context.PlayerGroupInvites.AsNoTracking().Where(i => i.RecipientId == characterId).OrderBy(i => i.CreatedAt).ToList()
            .Select(i => new GroupInvite(i.Id, i.GroupId)).ToArray();

        var group = context.PlayerGroups.AsNoTracking().Include(g => g.Members).ThenInclude(m => m.Character).Include(g => g.Invites)
            .SingleOrDefault(g => g.Members.Any(m => m.CharacterId == characterId));

        if (group is null)
            return GroupView.None with { IncomingInvites = incoming };

        return new GroupView(group.Id, group.Members.Count > 1, group.LeaderId,
            [.. group.Members.OrderBy(m => m.JoinedAt).Select(m => new GroupMember(m.CharacterId, m.Character?.Name ?? ""))],
            [.. group.Invites.OrderBy(i => i.CreatedAt).Select(i => i.RecipientId)], incoming);
    }

    public static bool AreGrouped(Guid first, Guid second)
    {
        using var context = GameDatabase.Context();

        return context.PlayerGroupMembers.Any(m => m.CharacterId == first
            && context.PlayerGroupMembers.Any(other => other.CharacterId == second && other.GroupId == m.GroupId));
    }

    public static string? Invite(Guid inviter, Guid recipient)
    {
        using var context = GameDatabase.Context();

        if (inviter == recipient || !context.Characters.Any(c => c.Id == recipient))
            return "there is no such player";

        if (context.PlayerGroupMembers.Any(m => m.CharacterId == recipient
            && context.PlayerGroupMembers.Count(other => other.GroupId == m.GroupId) > 1))
            return "the player is already in a group";

        var now = DateTimeOffset.UtcNow;
        var group = GroupOf(context, inviter);

        if (group is null)
        {
            group = new PlayerGroup { Id = Guid.NewGuid(), LeaderId = inviter, CreatedAt = now };
            group.Members.Add(new PlayerGroupMember { CharacterId = inviter, GroupId = group.Id, JoinedAt = now });
            context.PlayerGroups.Add(group);
        }

        if (group.LeaderId != inviter)
            return "only the leader can invite";

        if (group.Invites.Any(i => i.RecipientId == recipient))
            return "the player is already invited";

        if (group.Members.Count + group.Invites.Count >= ClientGroupComponent.MaxMembers)
            return "the group is full";

        context.PlayerGroupInvites.Add(new PlayerGroupInvite { Id = Guid.NewGuid(), GroupId = group.Id, RecipientId = recipient, CreatedAt = now });
        context.SaveChanges();
        return null;
    }

    public static Guid[]? Accept(Guid recipient, Guid inviteId)
    {
        using var context = GameDatabase.Context();

        if (context.PlayerGroupInvites.SingleOrDefault(i => i.Id == inviteId && i.RecipientId == recipient) is not { } invite)
            return null;

        var current = GroupOf(context, recipient);

        if (current is { Members.Count: > 1 })
            return null;

        Guid[] affected = [.. current?.Invites.Select(i => i.RecipientId) ?? []];

        if (current is not null)
            context.PlayerGroups.Remove(current);

        context.PlayerGroupInvites.Remove(invite);
        context.SaveChanges();
        context.PlayerGroupMembers.Add(new PlayerGroupMember { CharacterId = recipient, GroupId = invite.GroupId, JoinedAt = DateTimeOffset.UtcNow });
        context.SaveChanges();
        return affected;
    }

    public static Guid? Reject(Guid recipient, Guid inviteId)
    {
        using var context = GameDatabase.Context();

        if (context.PlayerGroupInvites.SingleOrDefault(i => i.Id == inviteId && i.RecipientId == recipient) is not { } invite)
            return null;

        var leader = context.PlayerGroups.Where(g => g.Id == invite.GroupId).Select(g => g.LeaderId).Single();

        context.PlayerGroupInvites.Remove(invite);
        context.SaveChanges();
        RemoveIfEmpty(context, invite.GroupId);
        return leader;
    }

    public static bool CancelInvite(Guid leader, Guid recipient)
    {
        using var context = GameDatabase.Context();

        if (GroupOf(context, leader) is not { } group || group.LeaderId != leader || group.Invites.SingleOrDefault(i => i.RecipientId == recipient) is not { } invite)
            return false;

        context.PlayerGroupInvites.Remove(invite);
        context.SaveChanges();
        RemoveIfEmpty(context, group.Id);
        return true;
    }

    public static Guid[] Remove(Guid character)
    {
        using var context = GameDatabase.Context();

        if (GroupOf(context, character) is not { } group)
            return [];

        Guid[] affected = [.. group.Members.Select(m => m.CharacterId), .. group.Invites.Select(i => i.RecipientId)];
        var rest = group.Members.Where(m => m.CharacterId != character).OrderBy(m => m.JoinedAt).ToList();

        if (rest.Count < 2)
        {
            context.PlayerGroups.Remove(group);
        }
        else
        {
            context.PlayerGroupMembers.Remove(group.Members.Single(m => m.CharacterId == character));

            if (group.LeaderId == character)
                group.LeaderId = rest[0].CharacterId;
        }

        context.SaveChanges();
        return affected;
    }

    private static void RemoveIfEmpty(SkySagaDbContext context, Guid groupId)
        => context.PlayerGroups.Where(g => g.Id == groupId && g.Members.Count < 2 && !g.Invites.Any()).ExecuteDelete();
}
