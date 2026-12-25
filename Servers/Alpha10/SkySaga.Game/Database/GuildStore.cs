using System.Linq;
using Microsoft.EntityFrameworkCore;
using SkySaga.Data;
using SkySaga.Data.Entities;

namespace SkySaga.Game.Database;

public sealed record GuildView(Guid Id, string Name, Guid Leader, int MemberLimit, Guid[] Members);

public sealed record GuildInviteView(Guid GuildId, string GuildName, Guid Inviter, string InviterName);

public static class GuildStore
{
    private static GuildView ToView(Guild guild)
        => new(guild.Id, guild.Name, guild.LeaderId, guild.MemberLimit, [.. guild.Members.OrderBy(m => m.JoinedAt).Select(m => m.CharacterId)]);

    public static GuildView? Load(Guid guildId)
    {
        using var context = GameDatabase.Context();

        return context.Guilds.AsNoTracking().Include(g => g.Members).SingleOrDefault(g => g.Id == guildId) is { } guild ? ToView(guild) : null;
    }

    public static GuildView? Of(Guid characterId)
    {
        using var context = GameDatabase.Context();

        return context.Guilds.AsNoTracking().Include(g => g.Members).SingleOrDefault(g => g.Members.Any(m => m.CharacterId == characterId)) is { } guild
            ? ToView(guild)
            : null;
    }

    public static bool IsMember(Guid guildId, Guid characterId)
    {
        using var context = GameDatabase.Context();
        return context.GuildMembers.Any(m => m.GuildId == guildId && m.CharacterId == characterId);
    }

    public static async Task<bool> IsMemberAsync(Guid guildId, Guid characterId)
    {
        await using var context = GameDatabase.Context();
        return await context.GuildMembers.AnyAsync(m => m.GuildId == guildId && m.CharacterId == characterId);
    }

    public static string? CharacterName(Guid characterId)
    {
        using var context = GameDatabase.Context();
        return context.Characters.Where(c => c.Id == characterId).Select(c => c.Name).SingleOrDefault();
    }

    public static bool HasBlocked(Guid characterId, Guid other)
    {
        using var context = GameDatabase.Context();
        return context.CharacterBlocks.Any(b => b.BlockerId == characterId && b.BlockedId == other);
    }

    public static bool IsNameTaken(string name)
    {
        using var context = GameDatabase.Context();
        return context.Guilds.Any(g => g.Name.ToLower() == name.ToLower());
    }

    public static bool IsTagTaken(string tag)
    {
        using var context = GameDatabase.Context();
        return context.Guilds.Any(g => g.Tag.ToLower() == tag.ToLower());
    }

    public static GuildView Create(Guid leader, string name, string tag, string description, int memberLimit, MapSpecInfo island)
    {
        using var context = GameDatabase.Context();
        var now = DateTimeOffset.UtcNow;
        var guild = new Guild { Id = Guid.NewGuid(), LeaderId = leader, Name = name, Tag = tag, Description = description, MemberLimit = memberLimit, CreatedAt = now };

        using var transaction = context.Database.BeginTransaction();

        guild.Members.Add(new GuildMember { CharacterId = leader, GuildId = guild.Id, JoinedAt = now });
        context.Guilds.Add(guild);
        context.GuildInvites.Where(i => i.RecipientId == leader).ExecuteDelete();
        WorldCatalog.GuildIsland(context, TemplateStore.DataDirectory, guild.Id, island);
        context.SaveChanges();
        transaction.Commit();

        return ToView(guild);
    }

    public static Guid AddIsland(Guid guildId, MapSpecInfo spec)
    {
        using var context = GameDatabase.Context();
        var island = WorldCatalog.GuildIsland(context, TemplateStore.DataDirectory, guildId, spec);

        context.SaveChanges();
        return island.Id;
    }

    public static int IslandCount(Guid guildId)
    {
        using var context = GameDatabase.Context();
        return context.Worlds.Count(w => w.OwnerGuildId == guildId && w.Kind == WorldKind.GuildIsland && w.PublishedOf == null);
    }

    public static int HomeIslandCount(Guid characterId)
    {
        using var context = GameDatabase.Context();
        return context.Worlds.Count(w => w.OwnerCharacterId == characterId && w.Kind == WorldKind.Island && w.PublishedOf == null);
    }

    public static void SetMemberLimit(Guid guildId, int limit)
    {
        using var context = GameDatabase.Context();
        context.Guilds.Where(g => g.Id == guildId).ExecuteUpdate(update => update.SetProperty(g => g.MemberLimit, limit));
    }

    public static void Invite(Guid guildId, Guid inviter, Guid recipient)
    {
        using var context = GameDatabase.Context();

        if (context.GuildInvites.Any(i => i.GuildId == guildId && i.RecipientId == recipient))
            return;

        context.GuildInvites.Add(new Data.Entities.GuildInvite { Id = Guid.NewGuid(), GuildId = guildId, InviterId = inviter, RecipientId = recipient, CreatedAt = DateTimeOffset.UtcNow });
        context.SaveChanges();
    }

    public static List<GuildInviteView> InvitesFor(Guid characterId)
    {
        using var context = GameDatabase.Context();

        return [.. context.GuildInvites.AsNoTracking().Where(i => i.RecipientId == characterId).OrderBy(i => i.CreatedAt)
            .Join(context.Guilds, i => i.GuildId, g => g.Id, (i, g) => new { i.InviterId, GuildId = g.Id, g.Name })
            .Join(context.Characters, i => i.InviterId, c => c.Id, (i, c) => new GuildInviteView(i.GuildId, i.Name, i.InviterId, c.Name))];
    }

    public static GuildInviteView? TakeInvite(Guid guildId, Guid recipient)
    {
        var invite = InvitesFor(recipient).Find(i => i.GuildId == guildId);

        using var context = GameDatabase.Context();
        context.GuildInvites.Where(i => i.GuildId == guildId && i.RecipientId == recipient).ExecuteDelete();

        return invite;
    }

    public static void Join(Guid guildId, Guid characterId)
    {
        using var context = GameDatabase.Context();

        context.GuildMembers.Add(new GuildMember { CharacterId = characterId, GuildId = guildId, JoinedAt = DateTimeOffset.UtcNow });
        context.SaveChanges();
        context.GuildInvites.Where(i => i.RecipientId == characterId).ExecuteDelete();
    }

    public static void Leave(Guid characterId)
    {
        using var context = GameDatabase.Context();
        context.GuildMembers.Where(m => m.CharacterId == characterId).ExecuteDelete();
    }

    public static void Disband(Guid guildId)
    {
        using var context = GameDatabase.Context();
        context.Guilds.Where(g => g.Id == guildId).ExecuteDelete();
    }
}
