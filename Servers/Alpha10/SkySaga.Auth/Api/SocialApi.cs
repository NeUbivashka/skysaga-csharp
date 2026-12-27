using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using SkySaga.Auth.Services;
using SkySaga.Data;
using SkySaga.Data.Entities;

namespace SkySaga.Auth.Api;

public static class SocialApi
{
    private const string SessionHeader = "X-RWPVT";
    private const string Route = "/api/social-graph";
    private const int DefaultPageSize = 20;
    private const int MaxGuildPageSize = 128;

    public static void MapSocialApi(this WebApplication app)
    {
        app.MapPost($"{Route}/character/profile/batch", ProfileBatchAsync);
        app.MapPost($"{Route}/character/relationship/info", RelationshipInfoAsync);

        app.MapPut($"{Route}/character/follow", FollowAsync);
        app.MapPost($"{Route}/character/unfollow", UnfollowAsync);
        app.MapPost($"{Route}/character/block", BlockAsync);
        app.MapPost($"{Route}/character/block/remove", UnblockAsync);
        app.MapPost($"{Route}/character/unfriend", UnfriendAsync);
        app.MapPost($"{Route}/character/buildpermission/update", UpdateBuildPermissionAsync);

        app.MapPut($"{Route}/friendrequest/create", CreateFriendRequestAsync);
        app.MapPost($"{Route}/friendrequest/cancel", CancelFriendRequestAsync);
        app.MapPost($"{Route}/friendrequest/accept", AcceptFriendRequestAsync);
        app.MapPost($"{Route}/friendrequest/reject", RejectFriendRequestAsync);

        app.MapPost($"{Route}/character/friends/info", FriendsAsync);
        app.MapPost($"{Route}/character/follows/info", FollowsAsync);
        app.MapPost($"{Route}/character/followedby/info", FollowedByAsync);
        app.MapPost($"{Route}/friendrequest/incoming", IncomingAsync);
        app.MapPost($"{Route}/friendrequest/outgoing", OutgoingAsync);
        app.MapGet($"{Route}/character/{{id:guid}}/blocked", BlockedAsync);

        app.MapGet($"{Route}/guilds/{{id:guid}}", GuildInfoAsync);
        app.MapPost($"{Route}/guilds/members/list/info", GuildMembersAsync);

        app.MapPost("/api/persistent-record/groups/info", GroupInfoAsync);
        app.MapPost("/api/persistent-record/characters/_findWithOnlineInfo", FindWithOnlineInfoAsync);
    }

    private static async Task<IResult> ProfileBatchAsync(HttpRequest request, AccountService accounts, IDbContextFactory<SkySagaDbContext> factory, GameTables tables, GameData gameData)
    {
        var viewer = await RequesterAsync(request, accounts);
        var body = await BodyAsync(request);
        var recipients = Uuids(body, "recipients");

        await using var db = await factory.CreateDbContextAsync();

        var characters = await db.Characters.AsNoTracking()
            .Where(c => recipients.Contains(c.Id))
            .Select(c => new
            {
                c.Id,
                c.Name,
                AccountCreated = c.Account!.CreatedAt,
                Follows = db.CharacterFollows.Count(f => f.FollowerId == c.Id),
                FollowedBy = db.CharacterFollows.Count(f => f.FollowedId == c.Id),
                Friends = db.Friendships.Count(f => f.CharacterId == c.Id),
                c.OnlineWorldId,
                c.CurrentSigil,
                c.CompletedChallenges,
                c.LearnedSigils,
                c.CustomisationData,
                Group = db.PlayerGroupMembers.Where(m => m.CharacterId == c.Id && db.PlayerGroupMembers.Count(other => other.GroupId == m.GroupId) > 1)
                    .Select(m => (Guid?)m.GroupId).FirstOrDefault(),
                Guild = db.GuildMembers.Where(m => m.CharacterId == c.Id)
                    .Join(db.Guilds, m => m.GuildId, g => g.Id, (m, g) => new { g.Id, g.Name, g.LeaderId }).FirstOrDefault()
            })
            .ToListAsync();

        var locations = await LocationsAsync(db, gameData, viewer, [.. characters.Select(c => c.OnlineWorldId).OfType<Guid>().Distinct()]);

        var result = characters.Select(c =>
        {
            var location = c.OnlineWorldId is { } online ? locations[online] : null;
            var data = OnlineData(c.Id, c.Name, location, SigilList(tables, c.CurrentSigil, PlayerSigils.Owned(gameData.Directory, c.CompletedChallenges, c.LearnedSigils)),
                tables.SignatureMaterial(c.CustomisationData));

            if (c.Group is { } group)
                data["groupUuid"] = group.ToString();

            if (c.Guild is { } guild)
            {
                data["guildUuid"] = guild.Id.ToString();
                data["guildName"] = guild.Name;
                data["guildRank"] = guild.LeaderId == c.Id ? 0 : 1;
            }

            return new
            {
                characterOnlineData = data,
                counts = new { follows = c.Follows, followedBy = c.FollowedBy, friends = c.Friends },
                accountCreated = c.AccountCreated.ToUnixTimeSeconds()
            };
        });

        var systemCharacters = recipients.Select(SystemCharacters.Find).OfType<SystemCharacter>().Select(SystemProfile);

        return Results.Json(new { result = result.Cast<object>().Concat(systemCharacters) });
    }

    private static object SystemProfile(SystemCharacter character)
    {
        var data = OnlineData(character.Id, character.Name, null, new Dictionary<string, object>
        {
            ["activeSigil"] = character.Sigil,
            ["number"] = 1,
            ["sigils"] = new[] { new Dictionary<string, object> { ["crc"] = character.Sigil, ["level"] = 0 } }
        }, null);

        data["systemCharacter"] = true;

        return new
        {
            characterOnlineData = data,
            counts = new { follows = 0, followedBy = 0, friends = 0 },
            accountCreated = 0L
        };
    }

    private static Dictionary<string, object> SigilList(GameTables tables, int? currentSigil, IReadOnlyList<(uint Index, uint Rank)> owned)
    {
        var named = owned.Where(sigil => tables.SigilName(sigil.Index) is not null).ToArray();

        return new Dictionary<string, object>
        {
            ["activeSigil"] = tables.SigilName(PlayerSigils.Current(currentSigil, owned)) ?? "",
            ["number"] = named.Length,
            ["sigils"] = named.Select(sigil => new Dictionary<string, object> { ["crc"] = tables.SigilName(sigil.Index)!, ["level"] = sigil.Rank }).ToArray()
        };
    }

    private sealed record Location(Guid World, Guid Instance, string? Biome, string? Adventure, Guid? Owner, string? OwnerType, Guid? GroupLock, bool MayJoin);

    private static async Task<Dictionary<Guid, Location>> LocationsAsync(SkySagaDbContext db, GameData gameData, Guid? viewer, Guid[] ids)
    {
        var worlds = await db.Worlds.AsNoTracking().Where(w => ids.Contains(w.Id)).ToDictionaryAsync(w => w.Id);
        var loaded = await db.LoadedWorlds.AsNoTracking().Where(w => ids.Contains(w.WorldId)).ToDictionaryAsync(w => w.WorldId);

        var owners = loaded.Values.Where(w => w.Kind == WorldKind.Adventure).Select(w => w.OwnerCharacterId).OfType<Guid>().ToArray();
        var groups = await db.PlayerGroupMembers.AsNoTracking().Where(m => owners.Contains(m.CharacterId)).ToDictionaryAsync(m => m.CharacterId, m => m.GroupId);

        var viewerGuild = await db.GuildMembers.AsNoTracking().Where(m => m.CharacterId == viewer).Select(m => (Guid?)m.GuildId).FirstOrDefaultAsync();
        var friends = await db.Friendships.AsNoTracking().Where(f => f.FriendId == viewer).Select(f => f.CharacterId).ToListAsync();
        var catalog = MapSpecCatalog.For(gameData.Directory);

        return ids.ToDictionary(id => id, id =>
        {
            var world = worlds.GetValueOrDefault(id);
            var instance = loaded.GetValueOrDefault(id);
            var kind = world?.Kind ?? instance?.Kind;
            var owner = world?.OwnerCharacterId ?? instance?.OwnerCharacterId;
            var guild = kind == WorldKind.GuildIsland && world?.VisitAccess == WorldAccess.Guild ? world.OwnerGuildId : null;
            var (biome, adventure) = PlaceOf(kind, catalog.Find(world?.MapSpec), instance?.MapSpec);

            var mayJoin = viewer is null || world?.PublishedOf is not null || kind switch
            {
                WorldKind.Hub or WorldKind.Adventure => true,
                WorldKind.Island or WorldKind.GuildIsland => owner == viewer || world?.VisitAccess == WorldAccess.Everyone || guild is not null,
                WorldKind.BlueprintStudio => owner == viewer || world?.BuildAccess == WorldAccess.Friends && owner is { } host && friends.Contains(host),
                _ => false
            };

            return new Location(world?.PublishedOf ?? id, id, biome, adventure, guild ?? owner, guild is not null ? "G" : owner is not null ? "C" : null,
                kind == WorldKind.Adventure ? owner is { } leader && groups.TryGetValue(leader, out var group) ? group : id : null, mayJoin);
        });
    }

    private static (string? Biome, string? Adventure) PlaceOf(WorldKind? kind, MapSpecInfo? spec, string? loadedSpec)
    {
        if (kind == WorldKind.Hub)
            return ("NPCfriend", "NPC_Friend_Adventure");

        if (spec is not null)
            return (spec.Biome, spec.Adventure);

        if (kind == WorldKind.Island)
            return ("Forest", "Home_Island_Adventure");

        if (loadedSpec is null)
            return (null, null);

        using var document = JsonDocument.Parse(loadedSpec);
        var named = document.RootElement[0];

        return (named[0].ValueKind == JsonValueKind.String ? named[0].GetString() : null, named[2].ValueKind == JsonValueKind.String ? named[2].GetString() : null);
    }

    private static Dictionary<string, object> OnlineData(Guid id, string name, Location? location, Dictionary<string, object> sigilList, string? playerMaterial)
    {
        var data = new Dictionary<string, object>
        {
            ["characterUuid"] = id.ToString(),
            ["characterName"] = name,
            ["featureUnlock"] = FeatureUnlocks.Unlocked.Where(feature => feature != "JumpToLocation" || location?.MayJoin != false).ToArray(),
            ["sigilList"] = sigilList
        };

        if (playerMaterial is not null)
            data["playerMaterialCRC"] = playerMaterial;

        if (location is null)
            return data;

        data["currentWorld"] = location.World.ToString();
        data["instanceUuid"] = location.Instance.ToString();

        if (location is { Biome: { } biome, Adventure: { } adventure })
        {
            data["currentWorldBiome"] = biome;
            data["currentWorldAdventure"] = adventure;
        }

        if (location is { Owner: { } owner, OwnerType: { } ownerType })
        {
            data["worldOwnerUuid"] = owner.ToString();
            data["worldOwnerType"] = ownerType;
        }

        if (location.GroupLock is { } groupLock)
            data["groupLock"] = groupLock.ToString();

        return data;
    }

    private static async Task<IResult> RelationshipInfoAsync(HttpRequest request, IDbContextFactory<SkySagaDbContext> factory)
    {
        var body = await BodyAsync(request);
        var requester = Uuids(body, "character").FirstOrDefault();
        var others = Uuids(body, "relationships");

        await using var db = await factory.CreateDbContextAsync();

        var openIslands = await db.Worlds.AsNoTracking()
            .Where(w => w.Kind == WorldKind.Island && w.PublishedOf == null && w.OwnerCharacterId != null
                && (w.OwnerCharacterId == requester || others.Contains(w.OwnerCharacterId.Value))
                && (w.BuildAccess == WorldAccess.Everyone || w.BuildAccess == WorldAccess.Friends))
            .Select(w => new { Owner = w.OwnerCharacterId!.Value, w.BuildAccess })
            .ToListAsync();

        var known = await db.Characters.AsNoTracking().Where(c => others.Contains(c.Id)).Select(c => c.Id).ToListAsync();

        var follows = await db.CharacterFollows.AsNoTracking()
            .Where(f => (f.FollowerId == requester && known.Contains(f.FollowedId)) || (f.FollowedId == requester && known.Contains(f.FollowerId)))
            .ToListAsync();
        var blocks = await db.CharacterBlocks.AsNoTracking()
            .Where(b => (b.BlockerId == requester && known.Contains(b.BlockedId)) || (b.BlockedId == requester && known.Contains(b.BlockerId)))
            .ToListAsync();
        var requests = await db.FriendRequests.AsNoTracking()
            .Where(r => (r.RequesterId == requester && known.Contains(r.RecipientId)) || (r.RecipientId == requester && known.Contains(r.RequesterId)))
            .ToListAsync();
        var grants = await db.BuildPermissions.AsNoTracking()
            .Where(p => (p.OwnerId == requester && known.Contains(p.GranteeId)) || (p.GranteeId == requester && known.Contains(p.OwnerId)))
            .ToListAsync();
        var friends = await db.Friendships.AsNoTracking()
            .Where(f => f.CharacterId == requester && known.Contains(f.FriendId))
            .Select(f => f.FriendId)
            .ToListAsync();

        bool Open(Guid owner, Guid other) => openIslands.Any(w => w.Owner == owner && (w.BuildAccess == WorldAccess.Everyone || friends.Contains(other)));

        var result = known.Select(other => new Dictionary<string, object>
        {
            ["character"] = other.ToString(),
            ["blocked"] = blocks.Any(b => b.BlockerId == requester && b.BlockedId == other),
            ["blockedBy"] = blocks.Any(b => b.BlockerId == other && b.BlockedId == requester),
            ["follows"] = follows.Any(f => f.FollowerId == requester && f.FollowedId == other),
            ["followedBy"] = follows.Any(f => f.FollowerId == other && f.FollowedId == requester),
            ["requesterCanBuildOnPlayersWorld"] = Open(other, other) || grants.Any(p => p.OwnerId == other && p.GranteeId == requester),
            ["playerCanBuildOnRequesterWorld"] = Open(requester, other) || grants.Any(p => p.OwnerId == requester && p.GranteeId == other),
            ["Friend"] = friends.Contains(other),
            ["incomingFriendRequest"] = requests.Any(r => r.RequesterId == requester && r.RecipientId == other),
            ["outgoingFriendRequest"] = requests.Any(r => r.RequesterId == other && r.RecipientId == requester)
        });

        result = result.Concat(others.Where(other => SystemCharacters.Find(other) is not null).Select(other => new Dictionary<string, object>
        {
            ["character"] = other.ToString(),
            ["blocked"] = false,
            ["blockedBy"] = false,
            ["follows"] = false,
            ["followedBy"] = false,
            ["requesterCanBuildOnPlayersWorld"] = false,
            ["playerCanBuildOnRequesterWorld"] = false,
            ["Friend"] = false,
            ["incomingFriendRequest"] = false,
            ["outgoingFriendRequest"] = false
        }));

        return Results.Json(new { result });
    }

    private static Task<IResult> FollowAsync(HttpRequest request, AccountService accounts, IDbContextFactory<SkySagaDbContext> factory)
        => ActAsync(request, accounts, factory, "follow", async (db, me, other, _) =>
        {
            if (await BlockedEitherWayAsync(db, me, other))
                return Refuse(StatusCodes.Status403Forbidden, "Blocked");

            if (!await db.CharacterFollows.AnyAsync(f => f.FollowerId == me && f.FollowedId == other))
                db.CharacterFollows.Add(new CharacterFollow { FollowerId = me, FollowedId = other, CreatedAt = DateTimeOffset.UtcNow });

            return null;
        });

    private static Task<IResult> UnfollowAsync(HttpRequest request, AccountService accounts, IDbContextFactory<SkySagaDbContext> factory)
        => ActAsync(request, accounts, factory, "unfollow", async (db, me, other, _) =>
        {
            await db.CharacterFollows.Where(f => f.FollowerId == me && f.FollowedId == other).ExecuteDeleteAsync();
            return null;
        });

    private static Task<IResult> BlockAsync(HttpRequest request, AccountService accounts, IDbContextFactory<SkySagaDbContext> factory)
        => ActAsync(request, accounts, factory, "block", async (db, me, other, _) =>
        {
            await db.CharacterFollows.Where(f => (f.FollowerId == me && f.FollowedId == other) || (f.FollowerId == other && f.FollowedId == me)).ExecuteDeleteAsync();
            await db.FriendRequests.Where(r => (r.RequesterId == me && r.RecipientId == other) || (r.RequesterId == other && r.RecipientId == me)).ExecuteDeleteAsync();
            await db.Friendships.Where(f => (f.CharacterId == me && f.FriendId == other) || (f.CharacterId == other && f.FriendId == me)).ExecuteDeleteAsync();

            if (!await db.CharacterBlocks.AnyAsync(b => b.BlockerId == me && b.BlockedId == other))
                db.CharacterBlocks.Add(new CharacterBlock { BlockerId = me, BlockedId = other, CreatedAt = DateTimeOffset.UtcNow });

            return null;
        });

    private static Task<IResult> UnblockAsync(HttpRequest request, AccountService accounts, IDbContextFactory<SkySagaDbContext> factory)
        => ActAsync(request, accounts, factory, "unblock", async (db, me, other, _) =>
        {
            await db.CharacterBlocks.Where(b => b.BlockerId == me && b.BlockedId == other).ExecuteDeleteAsync();
            return null;
        });

    private static Task<IResult> UnfriendAsync(HttpRequest request, AccountService accounts, IDbContextFactory<SkySagaDbContext> factory)
        => ActAsync(request, accounts, factory, "unfriend", async (db, me, other, _) =>
        {
            await db.Friendships.Where(f => (f.CharacterId == me && f.FriendId == other) || (f.CharacterId == other && f.FriendId == me)).ExecuteDeleteAsync();
            return null;
        });

    private static Task<IResult> CreateFriendRequestAsync(HttpRequest request, AccountService accounts, IDbContextFactory<SkySagaDbContext> factory)
        => ActAsync(request, accounts, factory, "friend request", async (db, me, other, body) =>
        {
            var message = Text(body, "message") ?? "";
            message = message.Length > 256 ? message[..256] : message;

            if (await BlockedEitherWayAsync(db, me, other))
                return Refuse(StatusCodes.Status403Forbidden, "Blocked");

            if (await db.Friendships.AnyAsync(f => f.CharacterId == me && f.FriendId == other))
                return null;

            if (await db.FriendRequests.AnyAsync(r => r.RequesterId == other && r.RecipientId == me))
            {
                await MakeFriendsAsync(db, me, other);
                return null;
            }

            if (!await db.FriendRequests.AnyAsync(r => r.RequesterId == me && r.RecipientId == other))
                db.FriendRequests.Add(new FriendRequest { RequesterId = me, RecipientId = other, Message = message, CreatedAt = DateTimeOffset.UtcNow });

            return null;
        });

    private static Task<IResult> CancelFriendRequestAsync(HttpRequest request, AccountService accounts, IDbContextFactory<SkySagaDbContext> factory)
        => ActAsync(request, accounts, factory, "cancel friend request", async (db, me, other, _) =>
        {
            await db.FriendRequests.Where(r => r.RequesterId == me && r.RecipientId == other).ExecuteDeleteAsync();
            return null;
        });

    private static Task<IResult> AcceptFriendRequestAsync(HttpRequest request, AccountService accounts, IDbContextFactory<SkySagaDbContext> factory)
        => ActAsync(request, accounts, factory, "accept friend request", async (db, me, other, _) =>
        {
            if (!await db.FriendRequests.AnyAsync(r => r.RequesterId == other && r.RecipientId == me))
                return Refuse(StatusCodes.Status404NotFound, "Friend request not found");

            await MakeFriendsAsync(db, me, other);
            return null;
        });

    private static Task<IResult> RejectFriendRequestAsync(HttpRequest request, AccountService accounts, IDbContextFactory<SkySagaDbContext> factory)
        => ActAsync(request, accounts, factory, "reject friend request", async (db, me, other, _) =>
        {
            await db.FriendRequests.Where(r => r.RequesterId == other && r.RecipientId == me).ExecuteDeleteAsync();
            return null;
        });

    private static Task<IResult> FriendsAsync(HttpRequest request, IDbContextFactory<SkySagaDbContext> factory)
        => ListAsync(request, factory, "characterOnlineData", "total",
            (db, me) => db.Friendships.Where(f => f.CharacterId == me).Select(f => f.FriendId));

    private static Task<IResult> FollowsAsync(HttpRequest request, IDbContextFactory<SkySagaDbContext> factory)
        => ListAsync(request, factory, "characterOnlineData", "total",
            (db, me) => db.CharacterFollows.Where(f => f.FollowerId == me).Select(f => f.FollowedId));

    private static Task<IResult> FollowedByAsync(HttpRequest request, IDbContextFactory<SkySagaDbContext> factory)
        => ListAsync(request, factory, "characterOnlineData", "total",
            (db, me) => db.CharacterFollows.Where(f => f.FollowedId == me).Select(f => f.FollowerId));

    private static Task<IResult> IncomingAsync(HttpRequest request, IDbContextFactory<SkySagaDbContext> factory)
        => ListAsync(request, factory, "results", "totalHits",
            (db, me) => db.FriendRequests.Where(r => r.RecipientId == me).Select(r => r.RequesterId));

    private static Task<IResult> OutgoingAsync(HttpRequest request, IDbContextFactory<SkySagaDbContext> factory)
        => ListAsync(request, factory, "results", "totalHits",
            (db, me) => db.FriendRequests.Where(r => r.RequesterId == me).Select(r => r.RecipientId));

    private static async Task<IResult> BlockedAsync(Guid id, IDbContextFactory<SkySagaDbContext> factory)
    {
        await using var db = await factory.CreateDbContextAsync();

        var result = await db.CharacterBlocks.AsNoTracking()
            .Where(b => b.BlockerId == id)
            .Join(db.Characters, b => b.BlockedId, c => c.Id, (b, c) => new { c.Id, c.Name })
            .OrderBy(c => c.Name)
            .ToListAsync();

        return Results.Json(new { result = result.Select(c => Entry(c.Id, c.Name)) });
    }

    private static async Task<IResult> FindWithOnlineInfoAsync(HttpRequest request, IDbContextFactory<SkySagaDbContext> factory)
    {
        var body = await BodyAsync(request);
        var prefix = Text(body, "nameStartsWith") ?? "";
        var startFrom = Math.Max(0, Number(body, "startFrom") ?? 0);
        var pageSize = Math.Clamp(Number(body, "pageSize") ?? DefaultPageSize, 1, 100);

        await using var db = await factory.CreateDbContextAsync();

        var query = db.Characters.AsNoTracking().Where(c => c.Name.ToLower().StartsWith(prefix.ToLower()));
        var count = await query.CountAsync();
        var page = await query.OrderBy(c => c.Name).Skip(startFrom).Take(pageSize).Select(c => new { c.Id, c.Name }).ToListAsync();

        Console.WriteLine($"[Social] find '{prefix}' -> {count}");

        return Results.Json(new { result = new Dictionary<string, object> { ["characters"] = page.Select(c => Entry(c.Id, c.Name)), ["count"] = count } });
    }

    private static async Task<IResult> UpdateBuildPermissionAsync(HttpRequest request, AccountService accounts, IDbContextFactory<SkySagaDbContext> factory)
    {
        var body = await BodyAsync(request);

        if (await RequesterAsync(request, accounts) is not { } me)
            return Refuse(StatusCodes.Status401Unauthorized, "No game session");

        if (Uuids(body, "character").FirstOrDefault() != me)
            return Refuse(StatusCodes.Status403Forbidden, "Not your character");

        var add = Uuids(body, "addBuildPermission").Where(id => id != me).ToList();
        var remove = Uuids(body, "removeBuildPermission");

        await using var db = await factory.CreateDbContextAsync();

        await db.BuildPermissions.Where(p => p.OwnerId == me && remove.Contains(p.GranteeId)).ExecuteDeleteAsync();

        var existing = await db.BuildPermissions.Where(p => p.OwnerId == me && add.Contains(p.GranteeId)).Select(p => p.GranteeId).ToListAsync();
        var known = await db.Characters.Where(c => add.Contains(c.Id)).Select(c => c.Id).ToListAsync();

        foreach (var grantee in known.Except(existing))
            db.BuildPermissions.Add(new BuildPermission { OwnerId = me, GranteeId = grantee, CreatedAt = DateTimeOffset.UtcNow });

        await db.SaveChangesAsync();
        Console.WriteLine($"[Social] build permission of {me}: +{string.Join(",", known)} -{string.Join(",", remove)}");

        return Results.Json(new { result = new { } });
    }

    private static async Task<IResult> ActAsync(HttpRequest request, AccountService accounts, IDbContextFactory<SkySagaDbContext> factory, string action,
        Func<SkySagaDbContext, Guid, Guid, JsonElement, Task<IResult?>> apply)
    {
        var body = await BodyAsync(request);
        var requester = Uuids(body, "requester").FirstOrDefault();
        var recipient = Uuids(body, "recipient").FirstOrDefault();

        if (await RequesterAsync(request, accounts) is not { } me)
            return Refuse(StatusCodes.Status401Unauthorized, "No game session");

        var other = requester == me ? recipient : recipient == me ? requester : Guid.Empty;

        if (other == Guid.Empty || other == me)
            return Refuse(StatusCodes.Status400BadRequest, "Invalid characters");

        await using var db = await factory.CreateDbContextAsync();

        if (!await db.Characters.AnyAsync(c => c.Id == other))
            return Refuse(StatusCodes.Status404NotFound, "Character not found");

        if (await apply(db, me, other, body) is { } refused)
        {
            Console.WriteLine($"[Social] {action} {me} -> {other} refused");
            return refused;
        }

        await db.SaveChangesAsync();
        Console.WriteLine($"[Social] {action} {me} -> {other}");

        return Results.Json(new { result = new { } });
    }

    private static async Task<IResult> ListAsync(HttpRequest request, IDbContextFactory<SkySagaDbContext> factory, string itemsKey, string totalKey,
        Func<SkySagaDbContext, Guid, IQueryable<Guid>> select)
    {
        var body = await BodyAsync(request);
        var me = Uuids(body, "character").FirstOrDefault();
        var firstResult = Math.Max(0, Number(body, "firstResult") ?? 0);
        var pageSize = Math.Clamp(Number(body, "pageSize") ?? DefaultPageSize, 1, 100);
        var filter = body.ValueKind == JsonValueKind.Object && body.TryGetProperty("filter", out var value) ? value : default;
        var prefix = Text(filter, "nameStartsWith") ?? "";

        await using var db = await factory.CreateDbContextAsync();

        var ids = select(db, me);
        var query = db.Characters.AsNoTracking().Where(c => ids.Contains(c.Id) && c.Name.ToLower().StartsWith(prefix.ToLower()));

        if (Flag(filter, "online") is { } online)
            query = query.Where(c => c.OnlineWorldId != null == online);

        if (Flag(filter, "includeFriends") is false)
            query = query.Where(c => !db.Friendships.Any(f => f.CharacterId == me && f.FriendId == c.Id));

        var total = await query.CountAsync();
        var page = await query.OrderBy(c => c.Name).Skip(firstResult).Take(pageSize).Select(c => new { c.Id, c.Name }).ToListAsync();

        return Results.Json(new { result = new Dictionary<string, object> { [itemsKey] = page.Select(c => Entry(c.Id, c.Name)), [totalKey] = total } });
    }

    private static async Task MakeFriendsAsync(SkySagaDbContext db, Guid me, Guid other)
    {
        await db.FriendRequests.Where(r => (r.RequesterId == me && r.RecipientId == other) || (r.RequesterId == other && r.RecipientId == me)).ExecuteDeleteAsync();

        var now = DateTimeOffset.UtcNow;

        if (!await db.Friendships.AnyAsync(f => f.CharacterId == me && f.FriendId == other))
            db.Friendships.Add(new Friendship { CharacterId = me, FriendId = other, CreatedAt = now });

        if (!await db.Friendships.AnyAsync(f => f.CharacterId == other && f.FriendId == me))
            db.Friendships.Add(new Friendship { CharacterId = other, FriendId = me, CreatedAt = now });

        if (!await db.CharacterFollows.AnyAsync(f => f.FollowerId == me && f.FollowedId == other))
            db.CharacterFollows.Add(new CharacterFollow { FollowerId = me, FollowedId = other, CreatedAt = now });

        if (!await db.CharacterFollows.AnyAsync(f => f.FollowerId == other && f.FollowedId == me))
            db.CharacterFollows.Add(new CharacterFollow { FollowerId = other, FollowedId = me, CreatedAt = now });
    }

    private static Task<bool> BlockedEitherWayAsync(SkySagaDbContext db, Guid me, Guid other)
        => db.CharacterBlocks.AnyAsync(b => (b.BlockerId == me && b.BlockedId == other) || (b.BlockerId == other && b.BlockedId == me));

    private static object Entry(Guid id, string name) => new { characterUuid = id.ToString(), characterName = name };

    internal static IResult Refuse(int status, string message) => Results.Json(new { error = new { errorCode = status, message } }, statusCode: status);

    internal static async Task<Guid?> RequesterAsync(HttpRequest request, AccountService accounts)
        => await accounts.FindSessionAsync(request.Headers[SessionHeader].ToString(), SessionKind.Game) is { } session
           && await accounts.GetCharacterAsync(session.AccountId) is { } character
            ? character.Id
            : null;

    private static async Task<IResult> GroupInfoAsync(HttpRequest request, IDbContextFactory<SkySagaDbContext> factory)
    {
        var id = Uuids(await BodyAsync(request), "groupUuid").FirstOrDefault();

        await using var db = await factory.CreateDbContextAsync();

        var leader = await db.PlayerGroups.AsNoTracking().Where(g => g.Id == id)
            .Join(db.Characters, g => g.LeaderId, c => c.Id, (g, c) => new { c.Id, c.Name })
            .SingleOrDefaultAsync();

        return leader is null
            ? Results.Json(new { error = new { errorCode = 11093, message = "The group does not exist" } })
            : Results.Json(new { result = new { leader = new { characterUUID = leader.Id, characterName = leader.Name } } });
    }

    private static async Task<IResult> GuildInfoAsync(Guid id, IDbContextFactory<SkySagaDbContext> factory)
    {
        await using var db = await factory.CreateDbContextAsync();

        var guild = await db.Guilds.AsNoTracking().Where(g => g.Id == id)
            .Select(g => new { g.LeaderId, g.CreatedAt, g.Name, g.Description, g.Tag, g.MemberLimit, MemberCount = g.Members.Count })
            .SingleOrDefaultAsync();

        return guild is null
            ? Refuse(StatusCodes.Status404NotFound, "Guild not found")
            : Results.Json(new
            {
                leader = guild.LeaderId.ToString(),
                createdSeconds = guild.CreatedAt.ToUnixTimeSeconds(),
                name = guild.Name,
                description = guild.Description,
                tag = guild.Tag,
                memberCount = guild.MemberCount,
                memberLimit = guild.MemberLimit
            });
    }

    private static async Task<IResult> GuildMembersAsync(HttpRequest request, IDbContextFactory<SkySagaDbContext> factory)
    {
        var body = await BodyAsync(request);
        var guild = Uuids(body, "guildUuid").FirstOrDefault();
        var viewer = Uuids(body, "viewingCharacterUuid").FirstOrDefault();
        var firstResult = Math.Max(0, Number(body, "firstResult") ?? 0);
        var pageSize = Math.Clamp(Number(body, "pageSize") ?? MaxGuildPageSize, 1, MaxGuildPageSize);
        var filter = body.ValueKind == JsonValueKind.Object && body.TryGetProperty("filter", out var value) ? value : default;
        var prefix = Text(filter, "nameStartsWith") ?? "";

        await using var db = await factory.CreateDbContextAsync();

        var query = db.GuildMembers.AsNoTracking().Where(m => m.GuildId == guild && m.Character!.Name.ToLower().StartsWith(prefix.ToLower()));

        if (Flag(filter, "online") is { } online)
            query = query.Where(m => m.Character!.OnlineWorldId != null == online);

        if (Flag(filter, "includeFriends") is false)
            query = query.Where(m => !db.Friendships.Any(f => f.CharacterId == viewer && f.FriendId == m.CharacterId));

        var total = await query.CountAsync();
        var page = await query.OrderBy(m => m.JoinedAt).Skip(firstResult).Take(pageSize).Select(m => new { m.CharacterId, m.Character!.Name }).ToListAsync();

        Console.WriteLine($"[Social] members of guild {guild}: {page.Count} of {total}, filter {(filter.ValueKind == JsonValueKind.Undefined ? "none" : filter.GetRawText())}");

        return Results.Json(new { total, characterOnlineData = page.Select(m => Entry(m.CharacterId, m.Name)) });
    }

    internal static bool? Flag(JsonElement body, string name)
        => body.ValueKind != JsonValueKind.Object || !body.TryGetProperty(name, out var value) ? null : value.ValueKind switch
        {
            JsonValueKind.True => true,
            JsonValueKind.False => false,
            _ => null
        };

    internal static async Task<JsonElement> BodyAsync(HttpRequest request)
    {
        try
        {
            using var body = await JsonDocument.ParseAsync(request.Body);
            var root = body.RootElement;

            return (root.ValueKind == JsonValueKind.Object && root.TryGetProperty("params", out var parameters) ? parameters : root).Clone();
        }
        catch (JsonException)
        {
            return default;
        }
    }

    internal static List<Guid> Uuids(JsonElement body, string name)
    {
        if (body.ValueKind != JsonValueKind.Object || !body.TryGetProperty(name, out var value))
            return [];

        var items = value.ValueKind == JsonValueKind.Array ? value.EnumerateArray().ToList() : [value];

        return [.. items.Where(item => item.ValueKind == JsonValueKind.String)
            .Select(item => Guid.TryParse(item.GetString(), out var id) ? id : Guid.Empty)
            .Where(id => id != Guid.Empty)];
    }

    internal static string? Text(JsonElement body, string name)
        => body.ValueKind == JsonValueKind.Object && body.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String ? value.GetString() : null;

    internal static int? Number(JsonElement body, string name)
    {
        if (body.ValueKind != JsonValueKind.Object || !body.TryGetProperty(name, out var value))
            return null;

        if (value.ValueKind == JsonValueKind.Number && value.TryGetInt32(out var number))
            return number;

        return value.ValueKind == JsonValueKind.String && int.TryParse(value.GetString(), out number) ? number : null;
    }
}
