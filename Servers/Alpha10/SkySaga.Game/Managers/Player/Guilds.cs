using System.Linq;
using SkySaga.Data;
using SkySaga.Game.Database;

namespace SkySaga.Game.Managers.Player;

public static class Guilds
{
    private const string ChannelPrefix = "#guild_";

    private static readonly TimeSpan TravelTime = TimeSpan.FromMinutes(2);
    private static readonly Dictionary<Guid, DateTime> Travelling = [];

    private static MapSpecCatalog Islands => MapSpecCatalog.For(TemplateStore.DataDirectory);

    private static PlayerConnection? Online(Server server, Guid characterId)
        => server.Worlds.Loaded.SelectMany(world => world.Connections.GetAllConnections())
            .FirstOrDefault(connection => connection.CharacterId == characterId && connection.IsPlayerInitialized && !connection.HasLeftForAnotherWorld);

    public static async Task<bool> MayJoinChannelAsync(string? characterId, string channel)
        => !channel.StartsWith(ChannelPrefix, StringComparison.OrdinalIgnoreCase)
            || Guid.TryParse(channel[ChannelPrefix.Length..], out var guild) && Guid.TryParse(characterId, out var character)
                && await GuildStore.IsMemberAsync(guild, character);

    public static void Refresh(PlayerConnection connection)
    {
        if (connection.CharacterId is not { } characterId)
            return;

        var guild = GuildStore.Of(characterId);

        if (connection.PlayerEntity.TryGetComponent<ClientGuildComponent>(out var component))
        {
            component.UpgradeData = guild is null ? GuildRules.Creation : GuildRules.NextUpgrade(guild.MemberLimit);
            component.CharacterRank = guild?.Leader == characterId ? GuildRules.LeaderRank : GuildRules.MemberRank;
            component.GuildLeaderUuid = guild?.Leader;
            component.GuildId = guild?.Id;
        }

        if (connection.PlayerEntity.TryGetComponent<ClientIslandRestrictionComponent>(out var islands))
        {
            islands.HomeIslandCount = (uint)GuildStore.HomeIslandCount(characterId);
            islands.BlueprintStudioCount = (uint)BlueprintStore.StudioCount(characterId);
            islands.GuildIslandCount = guild is null ? 0 : (uint)GuildStore.IslandCount(guild.Id);
        }
    }

    private static void RefreshMembers(Server server, Guid guildId)
    {
        foreach (var characterId in GuildStore.Load(guildId)?.Members ?? [])
        {
            if (Online(server, characterId) is not { } connection)
                continue;

            Refresh(connection);

            if (connection.PlayerEntity.TryGetComponent<ClientGuildComponent>(out var component))
                component.ReloadGuild();
        }
    }

    private static void Answer(PlayerConnection connection, GuildOperation operation, Guid? guildId, GuildResult result)
    {
        connection.SendAfterSync(new GuildOperationResult { Operation = (uint)operation, GuildUuid = guildId, Result = (int)result });
        Console.WriteLine($"[Guilds] {operation} by {connection.CharacterName} for {guildId?.ToString() ?? "no guild"}: {result}.");
    }

    private static void Notify(Server server, Guid recipient, GuildNotice notice, Guid guildId, string guildName, Guid subject, string subjectName)
    {
        if (Online(server, recipient) is not { HasEnteredGameplay: true } connection)
            return;

        connection.SendAfterSync(new GuildNotification { Kind = (uint)notice, GuildUuid = guildId, GuildName = guildName, PlayerName = subjectName, CharacterUuid = subject });
        Console.WriteLine($"[Guilds] {notice} of {subjectName} sent to {connection.CharacterName}.");
    }

    private static void NotifyMembers(Server server, GuildView guild, GuildNotice notice, Guid subject, string subjectName)
    {
        foreach (var member in guild.Members.Where(member => member != subject))
            Notify(server, member, notice, guild.Id, guild.Name, subject, subjectName);
    }

    private static bool Pay(PlayerConnection connection, uint cost)
    {
        var currency = Util.ComputeCrc32(GuildRules.Currency);

        if (!connection.PlayerEntity.TryGetComponent<ClientWalletComponent>(out var wallet) || wallet.Balance(currency) < cost)
            return false;

        wallet.Add(currency, -(int)cost);
        return true;
    }

    public static void Create(PlayerConnection connection, string name, string description, string tag, uint? biomeCrc)
    {
        if (connection.CharacterId is not { } leader || !connection.IsPlayerInitialized)
            return;

        name = name.Trim();
        tag = tag.Trim();
        description = description.Trim();

        var result = GuildStore.Of(leader) is not null ? GuildResult.AlreadyInGuild : GuildRules.Check(name, tag, description);

        if (result == GuildResult.Success)
            result = GuildStore.IsNameTaken(name) ? GuildResult.NameInUse : GuildStore.IsTagTaken(tag) ? GuildResult.TagInUse : GuildResult.Success;

        if (result == GuildResult.Success && !Pay(connection, GuildRules.CreationCost))
            result = GuildResult.NoPermission;

        if (result != GuildResult.Success)
        {
            Answer(connection, GuildOperation.Create, null, result);
            return;
        }

        var biome = Islands.GuildIslandBiomes.FirstOrDefault(entry => Util.ComputeCrc32(entry) == biomeCrc);
        GuildView guild;

        try
        {
            guild = GuildStore.Create(leader, name, tag, description, GuildRules.InitialMemberLimit, Islands.InitialGuildIsland(biome));
        }
        catch (Exception exception)
        {
            Refund(connection, GuildRules.CreationCost);
            Console.WriteLine($"[Guilds] Creating '{name}' failed: {exception.GetBaseException().Message}");
            Answer(connection, GuildOperation.Create, null, GuildResult.InternalError);
            return;
        }

        connection.SaveState();
        Refresh(connection);
        Answer(connection, GuildOperation.Create, guild.Id, GuildResult.Success);
        GameEvents.Record("guild.create", connection.WorldManager.Info.Id, leader, new { guild = guild.Id, name, tag });
    }

    private static void Refund(PlayerConnection connection, uint cost)
    {
        if (connection.PlayerEntity.TryGetComponent<ClientWalletComponent>(out var wallet))
            wallet.Add(Util.ComputeCrc32(GuildRules.Currency), (int)cost);
    }

    public static void IncreaseMemberLimit(PlayerConnection connection, Guid? guildId)
    {
        if (connection.CharacterId is not { } characterId || !connection.IsPlayerInitialized)
            return;

        if (GuildStore.Of(characterId) is not { } guild || guild.Id != guildId)
        {
            Answer(connection, GuildOperation.IncreaseMemberLimit, guildId, GuildResult.NotInGuild);
            return;
        }

        var upgrade = GuildRules.NextUpgrade(guild.MemberLimit);

        if (guild.Leader != characterId || upgrade.MemberLimit == 0 || !Pay(connection, upgrade.SoftCost))
        {
            Answer(connection, GuildOperation.IncreaseMemberLimit, guildId, GuildResult.NoPermission);
            return;
        }

        GuildStore.SetMemberLimit(guild.Id, (int)upgrade.MemberLimit);
        connection.SaveState();
        RefreshMembers(connection.Server, guild.Id);
        Answer(connection, GuildOperation.IncreaseMemberLimit, guild.Id, GuildResult.Success);
    }

    public static void Invite(PlayerConnection connection, Guid? guildId, Guid? recipient)
    {
        if (connection.CharacterId is not { } inviter)
            return;

        var guild = GuildStore.Of(inviter);
        var name = recipient is { } target ? GuildStore.CharacterName(target) : null;
        var result = guild is null || guild.Id != guildId ? GuildResult.NotInGuild
            : guild.Leader != inviter ? GuildResult.NoPermission
            : name is null || recipient == inviter || GuildStore.HasBlocked(recipient!.Value, inviter) ? GuildResult.WrongRecipient
            : GuildStore.Of(recipient.Value) is not null ? GuildResult.AlreadyInGuild
            : guild.Members.Length >= guild.MemberLimit ? GuildResult.Full
            : GuildResult.Success;

        if (result == GuildResult.Success)
        {
            GuildStore.Invite(guild!.Id, inviter, recipient!.Value);
            Notify(connection.Server, recipient.Value, GuildNotice.InviteReceived, guild.Id, guild.Name, inviter, connection.CharacterName ?? "");
        }

        Answer(connection, GuildOperation.Invite, guildId, result);
    }

    public static void AnswerInvitation(PlayerConnection connection, Guid? guildId, bool accepted)
    {
        if (connection.CharacterId is not { } characterId || guildId is not { } id)
            return;

        var invite = GuildStore.TakeInvite(id, characterId);
        var guild = GuildStore.Load(id);

        if (invite is null || guild is null)
        {
            Answer(connection, GuildOperation.InvitationResult, id, GuildResult.WrongRecipient);
            return;
        }

        if (!accepted)
        {
            Notify(connection.Server, invite.Inviter, GuildNotice.InviteDeclined, guild.Id, guild.Name, characterId, connection.CharacterName ?? "");
            Console.WriteLine($"[Guilds] {connection.CharacterName} declined to join {guild.Name}.");
            return;
        }

        var result = GuildStore.Of(characterId) is not null ? GuildResult.AlreadyInGuild
            : guild.Members.Length >= guild.MemberLimit ? GuildResult.Full
            : GuildResult.Success;

        if (result == GuildResult.Success)
        {
            GuildStore.Join(guild.Id, characterId);
            RefreshMembers(connection.Server, guild.Id);
            NotifyMembers(connection.Server, guild, GuildNotice.MemberJoined, characterId, connection.CharacterName ?? "");
        }

        Answer(connection, GuildOperation.InvitationResult, id, result);
    }

    public static void Leave(PlayerConnection connection, Guid? guildId)
    {
        if (connection.CharacterId is not { } characterId)
            return;

        var guild = GuildStore.Of(characterId);
        var result = guild is null || guild.Id != guildId ? GuildResult.NotInGuild
            : guild.Leader == characterId && guild.Members.Length > 1 ? GuildResult.NoPermission
            : GuildResult.Success;

        if (result == GuildResult.Success)
        {
            RemoveMember(connection.Server, guild!, characterId);
            NotifyMembers(connection.Server, guild!, GuildNotice.MemberLeft, characterId, connection.CharacterName ?? "");
        }

        Answer(connection, GuildOperation.Leave, guildId, result);
    }

    public static void Remove(PlayerConnection connection, Guid? guildId, Guid? target)
    {
        if (connection.CharacterId is not { } leader)
            return;

        var guild = GuildStore.Of(leader);
        var result = guild is null || guild.Id != guildId ? GuildResult.NotInGuild
            : guild.Leader != leader ? GuildResult.NoPermission
            : target is not { } member || member == leader || !guild.Members.Contains(member) ? GuildResult.WrongRecipient
            : GuildResult.Success;

        if (result == GuildResult.Success)
        {
            var name = GuildStore.CharacterName(target!.Value) ?? "";

            Notify(connection.Server, target.Value, GuildNotice.Kicked, guild!.Id, guild.Name, target.Value, name);
            RemoveMember(connection.Server, guild, target.Value);
            NotifyMembers(connection.Server, guild, GuildNotice.MemberLeft, target.Value, name);
        }

        Answer(connection, GuildOperation.Remove, guildId, result);
    }

    private static void RemoveMember(Server server, GuildView guild, Guid characterId)
    {
        if (guild.Members.Length == 1)
        {
            GuildStore.Disband(guild.Id);
            Console.WriteLine($"[Guilds] {guild.Name} disbanded: the last member left.");
        }
        else
        {
            GuildStore.Leave(characterId);
        }

        RefreshMembers(server, guild.Id);
        server.LeaveChatChannel?.Invoke(characterId.ToString(), ChannelPrefix + guild.Id);

        if (Online(server, characterId) is not { } connection)
            return;

        Refresh(connection);

        if (connection.WorldManager.Info.OwnerGuildId != guild.Id)
            return;

        if (connection.PlayerEntity.TryGetComponent<ClientPlayerAspectsComponent>(out var aspects))
        {
            var canBuild = WorldStore.CanBuild(connection.WorldManager.Info, characterId);

            aspects.CanEditMap = canBuild;
            aspects.CanCreateDevices = canBuild;
            aspects.CanDamageDevices = canBuild;
        }

        if (!connection.WorldManager.Info.CanVisit(characterId))
            WorldTravel.Request(connection, characterId, "leaving the guild island", _ => WorldStore.Hub());
    }

    public static bool CreateIsland(PlayerConnection connection, uint mapSpecCrc)
    {
        if (connection.CharacterId is not { } characterId
            || Islands.GuildIslands.FirstOrDefault(entry => Util.ComputeCrc32(entry.Name) == mapSpecCrc) is not { } spec
            || GuildStore.Of(characterId) is not { } guild || guild.Leader != characterId)
        {
            Console.WriteLine($"[Guilds] {connection.CharacterName} may not create a guild island from 0x{mapSpecCrc:X8}.");
            return false;
        }

        var island = GuildStore.AddIsland(guild.Id, spec);

        RefreshMembers(connection.Server, guild.Id);
        connection.SendAfterSync(new ExtraGuildIslandCreated { IslandUuid = island });
        Console.WriteLine($"[Guilds] {guild.Name} owns a new {spec.Biome} island {island}.");
        return true;
    }

    public static bool IsIslandDeed(uint mapSpecCrc) => Islands.GuildIslands.Any(entry => Util.ComputeCrc32(entry.Name) == mapSpecCrc);

    public static void Travels(Guid characterId) => Travelling[characterId] = DateTime.UtcNow;

    public static void GameplayStarted(PlayerConnection connection)
    {
        if (connection.CharacterId is not { } characterId)
            return;

        if (GuildStore.Of(characterId) is { } guild)
        {
            if (!Travelling.TryGetValue(characterId, out var left) || DateTime.UtcNow - left > TravelTime)
                NotifyMembers(connection.Server, guild, GuildNotice.MemberOnline, characterId, connection.CharacterName ?? "");
        }
        else
        {
            foreach (var invite in GuildStore.InvitesFor(characterId))
                Notify(connection.Server, characterId, GuildNotice.InviteReceived, invite.GuildId, invite.GuildName, invite.Inviter, invite.InviterName);
        }

        Travelling.Remove(characterId);
    }
}
