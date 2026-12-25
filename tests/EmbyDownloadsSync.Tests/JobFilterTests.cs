using EmbyDownloadsSync.Core.Domain;
using EmbyDownloadsSync.Core.Planning;

namespace EmbyDownloadsSync.Tests;

public sealed class JobFilterTests
{
    private static readonly DateTime Now = new(2026, 1, 31, 0, 0, 0, DateTimeKind.Utc);

    public static TheoryData<string, Action<JobFilter>> PassingFilters => new()
    {
        { "no filter", _ => { } },
        { "include glob", filter => filter.IncludeNamePattern = "star*" },
        { "include single-character glob", filter => filter.IncludeNamePattern = "Star ???s" },
        { "include regex", filter => { filter.PatternsAreRegularExpressions = true; filter.IncludeNamePattern = "war"; } },
        { "other name excluded", filter => filter.ExcludeNamePattern = "War*" },
        { "status included", filter => filter.IncludedStatuses = ["queued"] },
        { "user", filter => filter.UserId = 1 },
        { "category", filter => filter.Category = "latest" },
        { "unwatched", filter => filter.UnwatchedOnly = true },
        { "new content", filter => filter.SyncNewContent = false },
        { "quality", filter => filter.Quality = " CUSTOM " },
        { "bitrate bounds", filter => { filter.MinimumBitrate = 2_000; filter.MaximumBitrate = 2_000; } },
        { "item limit bounds", filter => { filter.MinimumItemLimit = 5; filter.MaximumItemLimit = 5; } },
        { "age boundary", filter => filter.MaximumAgeDays = 30 },
        { "one item included", filter => filter.IncludedItemIds = [2, 9] },
        { "other item excluded", filter => filter.ExcludedItemIds = [9] },
    };

    public static TheoryData<string, Action<JobFilter>> BlockingFilters => new()
    {
        { "partial glob", filter => filter.IncludeNamePattern = "Star" },
        { "excluded name", filter => filter.ExcludeNamePattern = "*WARS" },
        { "status not included", filter => filter.IncludedStatuses = ["Completed"] },
        { "status excluded", filter => filter.ExcludedStatuses = ["Queued"] },
        { "user", filter => filter.UserId = 2 },
        { "category", filter => filter.Category = "NextUp" },
        { "unwatched", filter => filter.UnwatchedOnly = false },
        { "new content", filter => filter.SyncNewContent = true },
        { "quality", filter => filter.Quality = "original" },
        { "profile", filter => filter.Profile = "tv" },
        { "container", filter => filter.Container = "mkv" },
        { "video codec", filter => filter.VideoCodec = "hevc" },
        { "audio codec", filter => filter.AudioCodec = "ac3" },
        { "bitrate too low", filter => filter.MinimumBitrate = 2_001 },
        { "bitrate too high", filter => filter.MaximumBitrate = 1_999 },
        { "item limit too low", filter => filter.MinimumItemLimit = 6 },
        { "item limit too high", filter => filter.MaximumItemLimit = 4 },
        { "too old", filter => filter.MaximumAgeDays = 29 },
        { "no included item", filter => filter.IncludedItemIds = [9] },
        { "excluded item", filter => filter.ExcludedItemIds = [2] },
    };

    [Theory]
    [MemberData(nameof(PassingFilters), DisableDiscoveryEnumeration = true)]
    public void MatchingJobsPass(string description, Action<JobFilter> configure) =>
        Assert.True(IsPlanned(configure), description);

    [Theory]
    [MemberData(nameof(BlockingFilters), DisableDiscoveryEnumeration = true)]
    public void OtherJobsAreFilteredOut(string description, Action<JobFilter> configure) =>
        Assert.False(IsPlanned(configure), description);

    [Fact]
    public void JobsWithoutAValueDoNotPassARange()
    {
        var job = new DownloadJob { TargetId = "phone", RequestedItemIds = [1] };

        Assert.Equal(PlanActionType.SkipFiltered, Plan(job, route => route.Filter.MaximumBitrate = int.MaxValue).Type);
        Assert.Equal(PlanActionType.SkipFiltered, Plan(job, route => route.Filter.MaximumItemLimit = int.MaxValue).Type);
        Assert.Equal(PlanActionType.SkipFiltered, Plan(job, route => route.Filter.MaximumAgeDays = 10).Type);
    }

    [Fact]
    public void OverridesReplaceEverySetting()
    {
        var copy = Plan(SourceJob(), route => route.Transform = new JobTransform
        {
            OverrideUserId = true,
            UserId = 7,
            UnwatchedOnly = false,
            SyncNewContent = true,
            ItemLimit = 8,
            Bitrate = 9,
            Quality = " high ",
            Profile = "tv",
            Container = "mkv",
            VideoCodec = "hevc",
            AudioCodec = "ac3",
        }).Job!;

        Assert.Equal(
            (7L, false, true, 8, 9, "high", "tv", "mkv", "hevc", "ac3"),
            (copy.UserId, copy.UnwatchedOnly, copy.SyncNewContent, copy.ItemLimit, copy.Bitrate, copy.Quality, copy.Profile, copy.Container, copy.VideoCodec, copy.AudioCodec));
    }

    [Fact]
    public void WithoutOverridesTheCopyKeepsEverySetting()
    {
        var source = SourceJob();

        var copy = Plan(source, _ => { }).Job!;

        Assert.Equal(JobIdentity.Key(source, JobMatchMode.Exact), JobIdentity.Key(copy, JobMatchMode.Exact));
        Assert.Equal("tablet", copy.TargetId);
        Assert.Null(copy.Id);
    }

    private static bool IsPlanned(Action<JobFilter> configure) =>
        Plan(SourceJob(), route => configure(route.Filter)).Type == PlanActionType.Create;

    private static PlanAction Plan(DownloadJob job, Action<SyncRoute> configure)
    {
        var route = new SyncRoute { SourceDeviceIds = ["phone"], TargetDeviceIds = ["tablet"] };
        configure(route);
        var plan = new SyncPlanner().Build(new PlanningSnapshot { CapturedUtc = Now, KnownDeviceIds = ["phone", "tablet"], Jobs = [job] }, [route]);
        Assert.Empty(plan.Warnings);
        return Assert.Single(plan.Actions);
    }

    private static DownloadJob SourceJob() => new()
    {
        Id = 1,
        TargetId = "phone",
        Name = "Star Wars",
        RequestedItemIds = [1, 2],
        UserId = 1,
        ParentId = 3,
        Category = "Latest",
        Status = "Queued",
        UnwatchedOnly = true,
        SyncNewContent = false,
        ItemLimit = 5,
        Bitrate = 2_000,
        Quality = "custom",
        Profile = "mobile",
        Container = "mp4",
        VideoCodec = "h264",
        AudioCodec = "aac",
        DateCreatedUtc = Now.AddDays(-30),
    };
}
