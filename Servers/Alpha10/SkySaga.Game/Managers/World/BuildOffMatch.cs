using System.Linq;
using SkySaga.Data.Entities;
using SkySaga.Game.Database;

namespace SkySaga.Game.Managers.World;

public sealed class BuildOffMatch : WorldMatch
{
    private const string EntityName = "BuildOff";
    private const string MailTitle = "BUILDOFF_REWARD_MAIL_TITLE";
    private const string MailBody = "BUILDOFF_REWARD_MAIL_BODY";
    private const string MailSender = "TIMED_ADVENTURE_MESSAGE_FROM";
    private const int TokensPerVoter = 3;

    private sealed class Contestant(Guid character, BuildOffPlot plot)
    {
        public Guid Character => character;
        public BuildOffPlot Plot => plot;
        public int EntityId { get; set; }
        public Guid? Photo { get; set; }
        public int Score { get; set; }
        public int Rank { get; set; }
        public bool Voted { get; set; }
        public bool Disqualified { get; set; }
        public Contestant? Visiting { get; set; }
    }

    private readonly IWorldManager _world;
    private readonly ClientBuildOffComponent _component;
    private readonly List<Contestant> _contestants;
    private readonly BuildOffTopic _topic;
    private DateTime? _deadlineUtc;
    private int _visitRound;
    private bool _over;

    public override int EntityId { get; }

    public override int MinimumPlayers => BuildOffRules.Data.MinimumPlayers;

    public override double? CraftingSeconds => BuildOffRules.Data.CraftingSeconds;

    public BuildOffStage Stage => _component.CurrentState;

    public override bool IsBuilding => Stage == BuildOffStage.Build && !_over;

    private BuildOffMatch(IWorldManager world, Entity entity, ClientBuildOffComponent component)
    {
        var topics = BuildOffRules.Data.Topics;

        _world = world;
        _component = component;
        _topic = topics[Random.Shared.Next(topics.Length)];
        _contestants = [.. (world.Info.Participants ?? []).Zip(BuildOffRules.Data.Plots, (character, plot) => new Contestant(character, plot))];
        _component.TopicCrc = Util.ComputeCrc32(_topic.Name);
        EntityId = entity.Id;
        ShowContestants();
    }

    public static new BuildOffMatch? Create(IWorldManager world)
        => world.EntityManager.TryCreateEntity(EntityName, out var entity)
            && entity.TryGetComponent<ClientBuildOffComponent>(out var component) ? new BuildOffMatch(world, entity, component) : null;

    private Contestant? Find(Guid? character) => _contestants.Find(contestant => contestant.Character == character);

    public override (Vector3 Position, float YawDegrees)? PointFor(Guid? character)
        => Find(character) is not { } contestant ? null
            : (contestant.Visiting?.Plot.VisitorPoint ?? contestant.Plot.SpawnPoint, 0f);

    public override bool IsBuildable(Vector3Int voxel) => _contestants.Any(contestant => contestant.Plot.Contains(voxel));

    public override bool MayEdit(int entityId, Vector3Int voxel)
        => IsBuilding && _contestants.Find(contestant => contestant.EntityId == entityId)?.Plot.Contains(voxel) == true;

    public override int ItemLimit(uint itemCrc) => BuildOffRules.IsKept(itemCrc) ? int.MaxValue : 0;

    public override void Entered(PlayerConnection connection)
    {
        if (Find(connection.CharacterId) is not { } contestant)
            return;

        contestant.EntityId = connection.PlayerEntity.Id;
        ShowPermissions(connection);

        if (_over)
            connection.ReturnHomeDueUtc = DateTime.UtcNow;
    }

    private void ShowPermissions(PlayerConnection connection)
    {
        if (!connection.PlayerEntity.TryGetComponent<ClientPlayerAspectsComponent>(out var aspects))
            return;

        aspects.CanEditMap = IsBuilding;
        aspects.CanCreateDevices = IsBuilding;
        aspects.CanDamageDevices = false;
    }

    private void ShowContestants()
        => _component.UserDataList = [.. _contestants.Select(contestant => new BuildOffUser(contestant.Character, contestant.Photo,
            (uint)contestant.Score, (uint)contestant.Rank, contestant.Disqualified, contestant.Visiting?.Character))];

    public override void Tick(IEnumerable<PlayerConnection> connections)
    {
        if (_over)
            return;

        var now = DateTime.UtcNow;
        List<(Contestant Contestant, PlayerConnection Connection)> present = [.. connections
            .Where(connection => connection.IsPlayerInitialized && !connection.HasLeftForAnotherWorld)
            .Select(connection => (Find(connection.CharacterId)!, connection))
            .Where(player => player.Item1 is not null)];

        if (_deadlineUtc is null)
        {
            if (present.Any(player => player.Connection.HasEnteredGameplay))
                SetDeadline(BuildOffStage.WaitingForPlayers, now);

            return;
        }

        var minimum = BuildOffRules.Data.MinimumPlayers;

        if (Stage is > BuildOffStage.WaitingForPlayers and < BuildOffStage.Vote && present.Count < minimum)
        {
            Cancel(present, now);
            return;
        }

        var expired = now >= _deadlineUtc;

        switch (Stage)
        {
            case BuildOffStage.WaitingForPlayers when present.Count(player => player.Connection.HasEnteredGameplay) == _contestants.Count:
            case BuildOffStage.WaitingForPlayers when expired && present.Count >= minimum:
                Enter(BuildOffStage.Begin, present, now);
                break;
            case BuildOffStage.WaitingForPlayers when expired:
                Cancel(present, now);
                break;
            case BuildOffStage.Begin when expired:
                Enter(BuildOffStage.Build, present, now);
                break;
            case BuildOffStage.Build when expired:
                Enter(BuildOffStage.Finished, present, now);
                break;
            case BuildOffStage.Finished when expired:
                Enter(BuildOffStage.TakePhoto, present, now);
                break;
            case BuildOffStage.TakePhoto when expired || present.All(player => player.Contestant.Photo is not null):
                _visitRound = 0;
                Enter(BuildOffStage.Visit, present, now);
                VisitNext(present);
                break;
            case BuildOffStage.Visit when expired && _visitRound < _contestants.Count - 1:
                SetDeadline(BuildOffStage.Visit, now);
                VisitNext(present);
                break;
            case BuildOffStage.Visit when expired:
                foreach (var contestant in _contestants)
                    contestant.Visiting = null;

                ShowContestants();
                TeleportToPlots(present);
                Enter(BuildOffStage.Vote, present, now);
                break;
            case BuildOffStage.Vote when expired || present.All(player => player.Contestant.Voted):
                Rank();
                Enter(BuildOffStage.Awards, present, now);

                foreach (var (contestant, connection) in present)
                    Reward(connection, contestant);

                break;
            case BuildOffStage.Awards when expired:
            case BuildOffStage.TooManyQuitters when expired:
                Close(present, now);
                break;
        }
    }

    private void SetDeadline(BuildOffStage stage, DateTime now)
    {
        _deadlineUtc = now + BuildOffRules.Duration(stage);
        _component.TimerExpiryTime = RakNet.RakNet.GetTime() + (ulong)BuildOffRules.Duration(stage).TotalMilliseconds;
    }

    private void Enter(BuildOffStage stage, List<(Contestant Contestant, PlayerConnection Connection)> present, DateTime now)
    {
        SetDeadline(stage, now);
        _component.CurrentState = stage;

        foreach (var (_, connection) in present)
            ShowPermissions(connection);

        Console.WriteLine($"[BuildOff] {_world.Info.Id} {_topic.Name}: {stage} with {present.Count} of {_contestants.Count} players.");
    }

    private void Cancel(List<(Contestant Contestant, PlayerConnection Connection)> present, DateTime now)
    {
        Enter(BuildOffStage.TooManyQuitters, present, now);

        foreach (var (_, connection) in present)
            SendPrize(connection, BuildOffRules.Data.RewardSets[_topic.RewardSet].Consolation);
    }

    private void Close(List<(Contestant Contestant, PlayerConnection Connection)> present, DateTime now)
    {
        _over = true;

        foreach (var (_, connection) in present)
            connection.ReturnHomeDueUtc = now;

        Console.WriteLine($"[BuildOff] {_world.Info.Id} is over.");
    }

    private void VisitNext(List<(Contestant Contestant, PlayerConnection Connection)> present)
    {
        _visitRound++;

        for (var i = 0; i < _contestants.Count; i++)
            _contestants[i].Visiting = _contestants[(i + _visitRound) % _contestants.Count];

        ShowContestants();
        TeleportToPlots(present);
    }

    private void TeleportToPlots(List<(Contestant Contestant, PlayerConnection Connection)> present)
    {
        foreach (var (contestant, connection) in present)
            if (PointFor(contestant.Character) is var (position, yaw))
                connection.Teleport(position, yaw);
    }

    public void PhotoTaken(Guid character, Guid photo)
    {
        if (Stage != BuildOffStage.TakePhoto || Find(character) is not { } contestant)
            return;

        contestant.Photo = photo;
        ShowContestants();
    }

    public void Vote(PlayerConnection connection, List<(Guid User, uint Score)> scores)
    {
        if (Stage != BuildOffStage.Vote || Find(connection.CharacterId) is not { Voted: false } voter
            || scores.Any(entry => entry.User == voter.Character || Find(entry.User) is null)
            || scores.Sum(entry => entry.Score) > TokensPerVoter || scores.Select(entry => entry.User).Distinct().Count() != scores.Count)
        {
            Console.WriteLine($"[BuildOff] vote of {connection.CharacterName} refused in {Stage}: {string.Join(", ", scores)}.");
            return;
        }

        foreach (var (user, score) in scores)
            Find(user)!.Score += (int)score;

        voter.Voted = true;
        Console.WriteLine($"[BuildOff] {connection.CharacterName} votes {string.Join(", ", scores)}.");
    }

    private void Rank()
    {
        foreach (var contestant in _contestants)
            contestant.Disqualified = !contestant.Voted;

        foreach (var contestant in _contestants)
            contestant.Rank = 1 + _contestants.Count(other => contestant.Disqualified
                ? !other.Disqualified
                : !other.Disqualified && other.Score > contestant.Score);

        ShowContestants();
    }

    private void Reward(PlayerConnection connection, Contestant contestant)
    {
        var rewards = BuildOffRules.Data.RewardSets[_topic.RewardSet];

        if (contestant.Disqualified)
        {
            SendPrize(connection, rewards.Consolation);
            return;
        }

        var place = rewards.Places[Math.Min(contestant.Rank, rewards.Places.Length) - 1];

        SendPrize(connection, place.LootTable);
        JobExperience.Award(connection, place.Xp);
        JobChallengeProgress.BuildOffCompleted(connection, contestant.Rank);
        Medals.BuildOffCompleted(connection);
        Console.WriteLine($"[BuildOff] {connection.CharacterName} takes place {contestant.Rank} with {contestant.Score} points.");
    }

    private void SendPrize(PlayerConnection connection, string lootTable)
    {
        List<MailAttachment> prizes = [];

        foreach (var drop in LootTable.Roll(lootTable, MapSettings.BiomeOf(_world.Definition.Spec)))
            prizes.AddRange(Mailbox.Stacks(prizes.Count, drop.ItemCrc, drop.Count, LootTable.MaterialCrcs(drop.Materials), drop.TeachItem, perks: drop.Perks));

        Mailbox.Send(connection, new Mail(Guid.NewGuid(), DateTimeOffset.UtcNow, MailTitle, MailBody, MailSender, Localised: true),
            prizes, Math.Max(Mailbox.DefaultSlots, prizes.Count));

        if (connection.PlayerEntity.TryGetComponent<PvpInventoryComponent>(out var rewards))
            rewards.DelayedRewardsList = [new DelayedReward([.. prizes.Select(prize => new[] { AsStack(prize) })], MailTitle, MailBody, DelayedRewardKind.BuildOff)];
    }

    private static RewardStack AsStack(MailAttachment prize) => new(new InventoryItemRef
    {
        Kind = ItemTable.IndexOf(prize.ItemCrc),
        Amounts = [.. prize.Materials ?? []],
        TeachItemCrc = prize.TeachItem
    }, (uint)prize.Count);
}
