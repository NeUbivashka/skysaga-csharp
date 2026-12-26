using Microsoft.EntityFrameworkCore;
using SkySaga.Data.Entities;

namespace SkySaga.Data;

public class SkySagaDbContext(DbContextOptions<SkySagaDbContext> options) : DbContext(options)
{
    public DbSet<Account> Accounts => Set<Account>();
    public DbSet<Character> Characters => Set<Character>();
    public DbSet<CharacterCurrency> CharacterCurrencies => Set<CharacterCurrency>();
    public DbSet<InventoryItem> InventoryItems => Set<InventoryItem>();
    public DbSet<CharacterJob> CharacterJobs => Set<CharacterJob>();
    public DbSet<ActiveChallenge> ActiveChallenges => Set<ActiveChallenge>();
    public DbSet<CharacterMail> CharacterMails => Set<CharacterMail>();
    public DbSet<World> Worlds => Set<World>();
    public DbSet<MapTemplate> MapTemplates => Set<MapTemplate>();
    public DbSet<VoxelEdit> VoxelEdits => Set<VoxelEdit>();
    public DbSet<PlacedDevice> PlacedDevices => Set<PlacedDevice>();
    public DbSet<OreVein> OreVeins => Set<OreVein>();
    public DbSet<RemovedMapDevice> RemovedMapDevices => Set<RemovedMapDevice>();
    public DbSet<PlayerGroup> PlayerGroups => Set<PlayerGroup>();
    public DbSet<PlayerGroupMember> PlayerGroupMembers => Set<PlayerGroupMember>();
    public DbSet<PlayerGroupInvite> PlayerGroupInvites => Set<PlayerGroupInvite>();
    public DbSet<Guild> Guilds => Set<Guild>();
    public DbSet<GuildMember> GuildMembers => Set<GuildMember>();
    public DbSet<GuildInvite> GuildInvites => Set<GuildInvite>();
    public DbSet<LoadedWorld> LoadedWorlds => Set<LoadedWorld>();
    public DbSet<Checkpoint> Checkpoints => Set<Checkpoint>();
    public DbSet<GameEvent> GameEvents => Set<GameEvent>();
    public DbSet<AuthSession> AuthSessions => Set<AuthSession>();
    public DbSet<PasswordReset> PasswordResets => Set<PasswordReset>();
    public DbSet<Photo> Photos => Set<Photo>();
    public DbSet<PhotoLike> PhotoLikes => Set<PhotoLike>();
    public DbSet<CharacterFollow> CharacterFollows => Set<CharacterFollow>();
    public DbSet<FriendRequest> FriendRequests => Set<FriendRequest>();
    public DbSet<Friendship> Friendships => Set<Friendship>();
    public DbSet<CharacterBlock> CharacterBlocks => Set<CharacterBlock>();
    public DbSet<BuildPermission> BuildPermissions => Set<BuildPermission>();
    public DbSet<PublishedIsland> PublishedIslands => Set<PublishedIsland>();
    public DbSet<IslandVisit> IslandVisits => Set<IslandVisit>();
    public DbSet<IslandLike> IslandLikes => Set<IslandLike>();
    public DbSet<IslandFavourite> IslandFavourites => Set<IslandFavourite>();
    public DbSet<IslandEngagement> IslandEngagements => Set<IslandEngagement>();
    public DbSet<BlueprintDraft> BlueprintDrafts => Set<BlueprintDraft>();
    public DbSet<Blueprint> Blueprints => Set<Blueprint>();
    public DbSet<BlueprintProjector> BlueprintProjectors => Set<BlueprintProjector>();
    public DbSet<BlueprintLike> BlueprintLikes => Set<BlueprintLike>();
    public DbSet<Leaderboard> Leaderboards => Set<Leaderboard>();
    public DbSet<LeaderboardEntry> LeaderboardEntries => Set<LeaderboardEntry>();

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.Entity<Account>(account =>
        {
            account.HasIndex(a => a.Username).IsUnique();
            account.Property(a => a.Username).HasMaxLength(64);
            account.Property(a => a.Role).HasConversion<string>().HasMaxLength(16);
            account.Property(a => a.PasswordHash).HasMaxLength(256);
            account.HasIndex(a => a.EmailIndex).IsUnique();
            account.Property(a => a.EmailHint).HasMaxLength(128);
        });

        model.Entity<AuthSession>(session =>
        {
            session.HasIndex(s => s.TokenHash).IsUnique();
            session.HasIndex(s => s.RefreshHash).IsUnique();
            session.HasIndex(s => s.AccountId);
            session.Property(s => s.Kind).HasConversion<string>().HasMaxLength(16);
            session.HasOne(s => s.Account).WithMany().HasForeignKey(s => s.AccountId).OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<PasswordReset>(reset =>
        {
            reset.HasIndex(r => r.CodeHash).IsUnique();
            reset.HasOne(r => r.Account).WithMany().HasForeignKey(r => r.AccountId).OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<Character>(character =>
        {
            character.HasIndex(c => c.Name).IsUnique();
            character.Property(c => c.Name).HasMaxLength(64);
            character.HasOne(c => c.Account).WithMany(a => a.Characters).HasForeignKey(c => c.AccountId);
            character.OwnsOne(c => c.Settings, settings =>
            {
                settings.ToJson();
                settings.OwnsMany(s => s.Hotbar);
            });
            character.OwnsMany(c => c.KnownResources, known => known.ToJson());
            character.Property(c => c.MysteryBoxPrizes).HasColumnType("jsonb").HasDefaultValue("[]");
            character.Property(c => c.ShopPurchases).HasColumnType("jsonb").HasDefaultValue("[]");
            character.HasMany(c => c.Currencies).WithOne().HasForeignKey(c => c.CharacterId).OnDelete(DeleteBehavior.Cascade);
            character.HasMany(c => c.Inventory).WithOne().HasForeignKey(i => i.CharacterId).OnDelete(DeleteBehavior.Cascade);
            character.HasMany(c => c.Jobs).WithOne().HasForeignKey(j => j.CharacterId).OnDelete(DeleteBehavior.Cascade);
            character.HasMany(c => c.ActiveChallenges).WithOne().HasForeignKey(a => a.CharacterId).OnDelete(DeleteBehavior.Cascade);
            character.HasMany(c => c.Mails).WithOne().HasForeignKey(m => m.CharacterId).OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<CharacterCurrency>().HasKey(c => new { c.CharacterId, c.NameHash });
        model.Entity<InventoryItem>().HasKey(i => new { i.CharacterId, i.Slot });
        model.Entity<CharacterJob>().HasKey(j => new { j.CharacterId, j.Name });
        model.Entity<ActiveChallenge>().HasKey(a => new { a.CharacterId, a.Name });
        model.Entity<ActiveChallenge>().Property(a => a.TodoTimestamp).HasPrecision(20, 0);

        model.Entity<CharacterMail>(mail =>
        {
            mail.Property(m => m.Id).ValueGeneratedNever();
            mail.HasIndex(m => m.CharacterId);
            mail.Property(m => m.Subject).HasMaxLength(256);
            mail.Property(m => m.Sender).HasMaxLength(256);
            mail.Property(m => m.JobChallenge).HasMaxLength(128);
            mail.Property(m => m.Items).HasColumnType("jsonb");
        });

        model.Entity<Photo>(photo =>
        {
            photo.HasIndex(p => new { p.OwnerCharacterId, p.WorldId });
            photo.Property(p => p.Caption).HasMaxLength(256);
            photo.Property(p => p.Md5).HasMaxLength(32);
            photo.HasOne<Character>().WithMany().HasForeignKey(p => p.OwnerCharacterId).OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<PhotoLike>(like =>
        {
            like.HasKey(l => new { l.PhotoId, l.CharacterId });
            like.HasOne<Photo>().WithMany().HasForeignKey(l => l.PhotoId).OnDelete(DeleteBehavior.Cascade);
            like.HasOne<Character>().WithMany().HasForeignKey(l => l.CharacterId).OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<CharacterFollow>(follow =>
        {
            follow.HasKey(f => new { f.FollowerId, f.FollowedId });
            follow.HasIndex(f => f.FollowedId);
            follow.HasOne<Character>().WithMany().HasForeignKey(f => f.FollowerId).OnDelete(DeleteBehavior.Cascade);
            follow.HasOne<Character>().WithMany().HasForeignKey(f => f.FollowedId).OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<FriendRequest>(friendRequest =>
        {
            friendRequest.HasKey(r => new { r.RequesterId, r.RecipientId });
            friendRequest.HasIndex(r => r.RecipientId);
            friendRequest.Property(r => r.Message).HasMaxLength(256);
            friendRequest.HasOne<Character>().WithMany().HasForeignKey(r => r.RequesterId).OnDelete(DeleteBehavior.Cascade);
            friendRequest.HasOne<Character>().WithMany().HasForeignKey(r => r.RecipientId).OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<Friendship>(friendship =>
        {
            friendship.HasKey(f => new { f.CharacterId, f.FriendId });
            friendship.HasOne<Character>().WithMany().HasForeignKey(f => f.CharacterId).OnDelete(DeleteBehavior.Cascade);
            friendship.HasOne<Character>().WithMany().HasForeignKey(f => f.FriendId).OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<CharacterBlock>(block =>
        {
            block.HasKey(b => new { b.BlockerId, b.BlockedId });
            block.HasIndex(b => b.BlockedId);
            block.HasOne<Character>().WithMany().HasForeignKey(b => b.BlockerId).OnDelete(DeleteBehavior.Cascade);
            block.HasOne<Character>().WithMany().HasForeignKey(b => b.BlockedId).OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<BuildPermission>(permission =>
        {
            permission.HasKey(p => new { p.OwnerId, p.GranteeId });
            permission.HasIndex(p => p.GranteeId);
            permission.HasOne<Character>().WithMany().HasForeignKey(p => p.OwnerId).OnDelete(DeleteBehavior.Cascade);
            permission.HasOne<Character>().WithMany().HasForeignKey(p => p.GranteeId).OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<PlayerGroup>(group =>
        {
            group.HasOne<Character>().WithMany().HasForeignKey(g => g.LeaderId).OnDelete(DeleteBehavior.Cascade);
            group.HasMany(g => g.Members).WithOne().HasForeignKey(m => m.GroupId).OnDelete(DeleteBehavior.Cascade);
            group.HasMany(g => g.Invites).WithOne().HasForeignKey(i => i.GroupId).OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<PlayerGroupMember>(member =>
        {
            member.HasKey(m => m.CharacterId);
            member.HasOne(m => m.Character).WithMany().HasForeignKey(m => m.CharacterId).OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<PlayerGroupInvite>(invite =>
        {
            invite.HasIndex(i => new { i.GroupId, i.RecipientId }).IsUnique();
            invite.HasOne<Character>().WithMany().HasForeignKey(i => i.RecipientId).OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<Guild>(guild =>
        {
            guild.Property(g => g.Name).HasMaxLength(64);
            guild.Property(g => g.Tag).HasMaxLength(8);
            guild.Property(g => g.Description).HasMaxLength(256);
            guild.HasIndex(g => g.Name).IsUnique();
            guild.HasIndex(g => g.Tag).IsUnique();
            guild.HasOne<Character>().WithMany().HasForeignKey(g => g.LeaderId).OnDelete(DeleteBehavior.Cascade);
            guild.HasMany(g => g.Members).WithOne().HasForeignKey(m => m.GuildId).OnDelete(DeleteBehavior.Cascade);
            guild.HasMany(g => g.Invites).WithOne().HasForeignKey(i => i.GuildId).OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<GuildMember>(member =>
        {
            member.HasKey(m => m.CharacterId);
            member.HasOne(m => m.Character).WithMany().HasForeignKey(m => m.CharacterId).OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<GuildInvite>(invite =>
        {
            invite.HasIndex(i => new { i.GuildId, i.RecipientId }).IsUnique();
            invite.HasOne<Character>().WithMany().HasForeignKey(i => i.InviterId).OnDelete(DeleteBehavior.Cascade);
            invite.HasOne<Character>().WithMany().HasForeignKey(i => i.RecipientId).OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<LoadedWorld>(loaded =>
        {
            loaded.HasKey(w => w.WorldId);
            loaded.Property(w => w.Kind).HasConversion<string>().HasMaxLength(32);
            loaded.Property(w => w.MapSpec).HasColumnType("jsonb");
        });

        model.Entity<World>(world =>
        {
            world.HasIndex(w => w.Template);
            world.HasIndex(w => new { w.OwnerCharacterId, w.Kind });
            world.HasIndex(w => new { w.OwnerGuildId, w.Kind });
            world.Property(w => w.Template).HasMaxLength(128);
            world.Property(w => w.TemplateVersion).HasMaxLength(64);
            world.Property(w => w.Name).HasMaxLength(128);
            world.Property(w => w.MapSpec).HasMaxLength(128);
            world.Property(w => w.Kind).HasConversion<string>().HasMaxLength(32);
            world.Property(w => w.VisitAccess).HasConversion<string>().HasMaxLength(16);
            world.Property(w => w.BuildAccess).HasConversion<string>().HasMaxLength(16);
            world.HasIndex(w => w.PublishedOf);
            world.HasOne<World>().WithMany().HasForeignKey(w => w.PublishedOf).OnDelete(DeleteBehavior.Cascade);
            world.HasOne<MapTemplate>().WithMany().HasForeignKey(w => w.TemplateVersion).OnDelete(DeleteBehavior.Restrict);
        });

        model.Entity<PublishedIsland>(island =>
        {
            island.HasKey(i => i.WorldId);
            island.Property(i => i.Name).HasMaxLength(128);
            island.HasIndex(i => i.CopyId);
            island.HasOne<World>().WithOne().HasForeignKey<PublishedIsland>(i => i.WorldId).OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<BlueprintDraft>(draft =>
        {
            draft.HasKey(d => d.WorldId);
            draft.Property(d => d.WorldId).ValueGeneratedNever();
            draft.Property(d => d.State).HasConversion<string>().HasMaxLength(16);
            draft.Property(d => d.Name).HasMaxLength(128);
            draft.HasOne<World>().WithOne().HasForeignKey<BlueprintDraft>(d => d.WorldId).OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<Blueprint>(blueprint =>
        {
            blueprint.Property(b => b.Id).ValueGeneratedNever();
            blueprint.Property(b => b.Name).HasMaxLength(128);
            blueprint.HasIndex(b => new { b.CreatorId, b.CreatedAt });
            blueprint.HasIndex(b => new { b.Listed, b.CreatedAt });
            blueprint.HasOne<World>().WithMany().HasForeignKey(b => b.DraftWorldId).OnDelete(DeleteBehavior.SetNull);
            blueprint.HasOne<Character>().WithMany().HasForeignKey(b => b.CreatorId).OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<BlueprintProjector>(projector =>
        {
            projector.Property(p => p.Id).ValueGeneratedNever();
            projector.Property(p => p.Delivered).HasColumnType("jsonb");
            projector.HasOne<Blueprint>().WithMany().HasForeignKey(p => p.BlueprintId).OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<BlueprintLike>(like =>
        {
            like.HasKey(l => new { l.BlueprintId, l.CharacterId });
            like.HasOne<Blueprint>().WithMany().HasForeignKey(l => l.BlueprintId).OnDelete(DeleteBehavior.Cascade);
            like.HasOne<Character>().WithMany().HasForeignKey(l => l.CharacterId).OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<Leaderboard>(board =>
        {
            board.Property(b => b.Id).ValueGeneratedNever();
            board.Property(b => b.Kind).HasConversion<string>().HasMaxLength(16);
            board.HasIndex(b => new { b.WorldId, b.Kind, b.Published }).IsUnique();
            board.HasOne<World>().WithMany().HasForeignKey(b => b.WorldId).OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<LeaderboardEntry>(entry =>
        {
            entry.HasKey(e => new { e.LeaderboardId, e.CharacterId });
            entry.HasIndex(e => new { e.LeaderboardId, e.Score });
            entry.HasOne<Leaderboard>().WithMany().HasForeignKey(e => e.LeaderboardId).OnDelete(DeleteBehavior.Cascade);
            entry.HasOne<Character>().WithMany().HasForeignKey(e => e.CharacterId).OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<IslandVisit>(visit =>
        {
            visit.HasKey(v => new { v.WorldId, v.CharacterId, v.Day });
            visit.HasIndex(v => new { v.WorldId, v.VisitedAt });
            visit.HasOne<World>().WithMany().HasForeignKey(v => v.WorldId).OnDelete(DeleteBehavior.Cascade);
            visit.HasOne<Character>().WithMany().HasForeignKey(v => v.CharacterId).OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<IslandLike>(like =>
        {
            like.HasKey(l => new { l.WorldId, l.CharacterId });
            like.HasOne<World>().WithMany().HasForeignKey(l => l.WorldId).OnDelete(DeleteBehavior.Cascade);
            like.HasOne<Character>().WithMany().HasForeignKey(l => l.CharacterId).OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<IslandFavourite>(favourite =>
        {
            favourite.HasKey(f => new { f.CharacterId, f.WorldId });
            favourite.HasOne<World>().WithMany().HasForeignKey(f => f.WorldId).OnDelete(DeleteBehavior.Cascade);
            favourite.HasOne<Character>().WithMany().HasForeignKey(f => f.CharacterId).OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<IslandEngagement>(engagement =>
        {
            engagement.HasKey(e => new { e.WorldId, e.CharacterId });
            engagement.HasOne<World>().WithMany().HasForeignKey(e => e.WorldId).OnDelete(DeleteBehavior.Cascade);
            engagement.HasOne<Character>().WithMany().HasForeignKey(e => e.CharacterId).OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<MapTemplate>(template =>
        {
            template.Property(t => t.Id).HasMaxLength(64);
            template.Property(t => t.Name).HasMaxLength(128);
            template.HasIndex(t => t.Name);
        });

        model.Entity<VoxelEdit>(edit =>
        {
            edit.HasKey(e => new { e.WorldId, e.X, e.Y, e.Z });
            edit.HasOne<World>().WithMany().HasForeignKey(e => e.WorldId).OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<OreVein>(vein =>
        {
            vein.HasKey(e => new { e.WorldId, e.X, e.Y, e.Z });
            vein.HasOne<World>().WithMany().HasForeignKey(e => e.WorldId).OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<RemovedMapDevice>(device =>
        {
            device.HasKey(e => new { e.WorldId, e.ItemCrc, e.X, e.Y, e.Z });
            device.HasOne<World>().WithMany().HasForeignKey(e => e.WorldId).OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<PlacedDevice>(device =>
        {
            device.HasIndex(d => d.WorldId);
            device.Property(d => d.Items).HasColumnType("jsonb");
            device.Property(d => d.Logic).HasColumnType("jsonb").HasDefaultValue("{}");
            device.HasOne<World>().WithMany().HasForeignKey(d => d.WorldId).OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<Checkpoint>(checkpoint =>
        {
            checkpoint.HasKey(c => new { c.WorldId, c.CharacterId });
            checkpoint.HasOne<World>().WithMany().HasForeignKey(c => c.WorldId).OnDelete(DeleteBehavior.Cascade);
        });

        model.Entity<GameEvent>(gameEvent =>
        {
            gameEvent.HasIndex(e => e.Time);
            gameEvent.HasIndex(e => new { e.CharacterId, e.Time });
            gameEvent.Property(e => e.Kind).HasMaxLength(64);
            gameEvent.Property(e => e.Data).HasColumnType("jsonb");
        });
    }
}
