using System.Linq;

namespace SkySaga.Game.Components;

public record JobProgress(string Job, byte Rank, uint Experience, uint PrestigeRank)
{
    public List<string> NormalAvailable { get; init; } = [];
    public List<string> MasterAvailable { get; init; } = [];
}

public record ActiveJobChallenge(string Name, uint Progress)
{
    public HashSet<string> Subjects { get; init; } = [];
    public ulong ResetDeadline { get; init; }
}

public record ActiveRewardTrack(string Challenge, int Index, Guid Island, uint Stage, uint Progress);

public record QuestOffer(int EntityId, List<string> Quests);

public record JobChallengeRefresh(ulong ActiveTime, uint LastRefreshIndex, uint ActiveRefreshIndex);

public class ClientJobRankComponent : Component
{
    private const uint JobListEscape = 64;
    private const uint JobRankMax = 200;
    private const uint AvailableJobChallengeListEscape = 10;
    private const uint ActiveJobChallengeListEscape = 0x400;
    private const uint CompletedJobChallengeListEscape = 0x4000;
    private const uint QuestsForEntityListEscape = 8;
    private const uint QuestsEscape = 10;
    private const uint RewardTrackListEscape = 10;
    private const uint RewardTrackStageMax = 200;

    public bool LocationSpecificQuestsReady { get; set => SetIfChanged(ref field, value); } = true;

    public List<JobProgress> JobList { get; set => SetIfChanged(ref field, value); } = [];

    public List<ActiveJobChallenge> ActiveJobChallengeList { get; set => SetIfChanged(ref field, value); } = [];

    public List<string> CompletedJobChallengeList { get; set => SetIfChanged(ref field, value); } = [];

    public List<ActiveRewardTrack> ActiveRewardTrackList { get; set => SetIfChanged(ref field, value); } = [];

    public List<QuestOffer> QuestsForEntityList { get; set => SetIfChanged(ref field, value); } = [];

    public JobChallengeRefresh NormalJobChallengeRefreshData { get; set => SetIfChanged(ref field, value); } = new(0, 0, 0);

    public JobChallengeRefresh MasterJobChallengeRefreshData { get; set => SetIfChanged(ref field, value); } = new(0, 0, 0);

    public override bool TrySync(string parameterName, BitStream bitStream)
    {
        if (parameterName.Equals(nameof(LocationSpecificQuestsReady), StringComparison.OrdinalIgnoreCase))
        {
            bitStream.Write(LocationSpecificQuestsReady);
            return true;
        }

        if (parameterName.Equals(nameof(JobList), StringComparison.OrdinalIgnoreCase))
        {
            bitStream.WriteEscapedCount((uint)JobList.Count, JobListEscape);

            foreach (var job in JobList)
            {
                WriteCrc(bitStream, job.Job);
                bitStream.WriteRanged(Math.Min(job.Rank, JobRankMax), JobRankMax);
                bitStream.WriteFullWidthUInt32(job.Experience);
                WriteCrcList(bitStream, job.NormalAvailable, AvailableJobChallengeListEscape);
                WriteCrcList(bitStream, job.MasterAvailable, AvailableJobChallengeListEscape);
                bitStream.WriteFullWidthUInt32(job.PrestigeRank);
            }

            return true;
        }

        if (parameterName.Equals(nameof(ActiveJobChallengeList), StringComparison.OrdinalIgnoreCase))
        {
            bitStream.WriteEscapedCount((uint)ActiveJobChallengeList.Count, ActiveJobChallengeListEscape);

            foreach (var challenge in ActiveJobChallengeList)
                WriteActive(bitStream, challenge.Name, challenge.Progress, challenge.ResetDeadline);

            return true;
        }

        if (parameterName.Equals(nameof(ActiveRewardTrackList), StringComparison.OrdinalIgnoreCase))
        {
            bitStream.WriteEscapedCount((uint)ActiveRewardTrackList.Count, RewardTrackListEscape);

            foreach (var track in ActiveRewardTrackList)
            {
                bitStream.WriteRanged((uint)track.Index + 1, (uint)JobChallengeTable.Count);
                bitStream.WriteClientUuid(track.Island);
                WriteActive(bitStream, track.Challenge, track.Progress);
                bitStream.WriteRanged(Math.Min(track.Stage, RewardTrackStageMax), RewardTrackStageMax);
                bitStream.WriteFullWidthUInt32(track.Progress);
            }

            return true;
        }

        if (parameterName.Equals(nameof(QuestsForEntityList), StringComparison.OrdinalIgnoreCase))
        {
            bitStream.WriteEscapedCount((uint)QuestsForEntityList.Count, QuestsForEntityListEscape);

            foreach (var offer in QuestsForEntityList)
            {
                bitStream.WriteFullWidthUInt32((uint)offer.EntityId);
                bitStream.WriteEscapedCount((uint)offer.Quests.Count, QuestsEscape);

                foreach (var quest in offer.Quests)
                {
                    WriteCrc(bitStream, quest);
                    bitStream.WriteClientUuid(null);
                    bitStream.Write1();
                }
            }

            return true;
        }

        if (parameterName.Equals(nameof(NormalJobChallengeRefreshData), StringComparison.OrdinalIgnoreCase))
        {
            WriteRefresh(bitStream, NormalJobChallengeRefreshData);
            return true;
        }

        if (parameterName.Equals(nameof(MasterJobChallengeRefreshData), StringComparison.OrdinalIgnoreCase))
        {
            WriteRefresh(bitStream, MasterJobChallengeRefreshData);
            return true;
        }

        if (parameterName.Equals(nameof(CompletedJobChallengeList), StringComparison.OrdinalIgnoreCase))
        {
            WriteCrcList(bitStream, CompletedJobChallengeList, CompletedJobChallengeListEscape, sorted: true);
            return true;
        }

        return false;
    }

    private static void WriteActive(BitStream bitStream, string name, uint progress, ulong resetDeadline = 0)
    {
        WriteCrc(bitStream, name);
        bitStream.WriteFullWidthUInt32(progress);
        bitStream.Write0();
        bitStream.WriteUInt64(0);
        bitStream.WriteUInt64(resetDeadline);
        bitStream.WriteUInt64(0);
        bitStream.Write0();
        bitStream.Write0();
    }

    private static void WriteRefresh(BitStream bitStream, JobChallengeRefresh refresh)
    {
        bitStream.WriteUInt64(refresh.ActiveTime);
        bitStream.WriteFullWidthUInt32(refresh.LastRefreshIndex);
        bitStream.WriteFullWidthUInt32(refresh.ActiveRefreshIndex);
    }

    private static void WriteCrc(BitStream bitStream, string name)
    {
        bitStream.Write1();
        bitStream.WriteFullWidthUInt32(Util.ComputeCrc32(name));
    }

    private static void WriteCrcList(BitStream bitStream, IReadOnlyCollection<string> names, uint escape, bool sorted = false)
    {
        bitStream.WriteEscapedCount((uint)names.Count, escape);

        var crcs = names.Select(name => Util.ComputeCrc32(name));

        foreach (var crc in sorted ? crcs.Order() : crcs)
        {
            bitStream.Write1();
            bitStream.WriteFullWidthUInt32(crc);
        }
    }

    public (JobProgress Before, JobProgress After)? AddExperience(string jobName, uint amount)
    {
        if (!JobTable.TryGet(jobName, out var job))
            return null;

        var index = JobList.FindIndex(entry => entry.Job.Equals(job.Name, StringComparison.OrdinalIgnoreCase));
        var before = index >= 0 ? JobList[index] : new JobProgress(job.Name, 0, 0, 0);
        var rank = (int)before.Rank;
        var experience = (long)before.Experience + amount;

        while (rank < job.RankExperience.Length - 1 && experience >= job.RankExperience[rank])
            experience -= job.RankExperience[rank++];

        if (rank == job.RankExperience.Length - 1)
            experience = Math.Min(experience, job.RankExperience[rank]);

        var after = before with { Rank = (byte)rank, Experience = (uint)experience };
        List<JobProgress> list = [.. JobList];

        if (index >= 0)
            list[index] = after;
        else
            list.Add(after);

        JobList = list;
        return (before, after);
    }
}
