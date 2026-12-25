using EmbyDownloadsSync.Core.Domain;
using EmbyDownloadsSync.Core.Planning;

namespace EmbyDownloadsSync.Tests;

public sealed class SyncPlannerTests
{
    [Fact]
    public void OneToManyCreatesMissingJobsOnEveryTarget()
    {
        var plan = Plan(Route(SyncTopology.OneToMany, ["phone"], ["tablet", "laptop"]), Job("phone", "Movie", 1, 2));

        Assert.Equal(2, plan.CreateCount);
        Assert.Contains(plan.Actions, action => action.TargetDeviceId == "tablet" && action.Job!.RequestedItemIds.SequenceEqual([1L, 2L]));
        Assert.Contains(plan.Actions, action => action.TargetDeviceId == "laptop");
    }

    [Fact]
    public void ExistingJobsAreIdempotentlySkipped()
    {
        var route = Route(SyncTopology.OneToMany, ["phone"], ["tablet"]);
        var plan = Plan(route, Job("phone", "Movie", 1), Job("tablet", "Movie", 1));

        Assert.Equal(0, plan.CreateCount);
        Assert.Single(plan.Actions, action => action.Type == PlanActionType.SkipExisting);
    }

    [Fact]
    public void BidirectionalUsesFrozenSnapshotWithoutCascading()
    {
        var route = Route(SyncTopology.Bidirectional, ["phone"], ["tablet"]);
        var plan = Plan(route, Job("phone", "A", 1), Job("tablet", "B", 2));

        Assert.Equal(2, plan.CreateCount);
        Assert.Single(plan.Actions, action => action.TargetDeviceId == "phone" && action.Job!.Name == "B");
        Assert.Single(plan.Actions, action => action.TargetDeviceId == "tablet" && action.Job!.Name == "A");
    }

    [Fact]
    public void FilterAndTransformAreAppliedBeforePlanning()
    {
        var route = Route(SyncTopology.OneToMany, ["phone"], ["tablet"]);
        route.Filter.IncludeNamePattern = "Keep*";
        route.Transform.Bitrate = 5_000_000;

        var plan = Plan(route, Job("phone", "Keep this", 1), Job("phone", "Ignore this", 2));

        var create = Assert.Single(plan.Actions, action => action.Type == PlanActionType.Create);
        Assert.Equal("Keep this", create.Job!.Name);
        Assert.Equal(5_000_000, create.Job.Bitrate);
        Assert.Single(plan.Actions, action => action.Type == PlanActionType.SkipFiltered);
    }

    [Fact]
    public void TechnicalAndBehaviorFiltersCanBeCombined()
    {
        var route = Route(SyncTopology.OneToMany, ["phone"], ["tablet"]);
        route.Filter = new JobFilter
        {
            UnwatchedOnly = true,
            SyncNewContent = true,
            Quality = "High",
            Profile = "Mobile",
            VideoCodec = "h264",
            MinimumBitrate = 2_000_000,
            IncludedItemIds = [2],
        };
        var accepted = Job("phone", "Accepted", 1, 2);
        accepted.Quality = "high";
        accepted.Profile = "mobile";
        accepted.VideoCodec = "H264";
        accepted.Bitrate = 3_000_000;
        var rejected = Job("phone", "Rejected", 2);
        rejected.Quality = "Low";
        rejected.Profile = "Mobile";
        rejected.VideoCodec = "h264";
        rejected.Bitrate = 3_000_000;

        var plan = Plan(route, accepted, rejected);

        Assert.Single(plan.Actions, action => action.Type == PlanActionType.Create && action.Job!.Name == "Accepted");
        Assert.Single(plan.Actions, action => action.Type == PlanActionType.SkipFiltered && action.Job!.Name == "Rejected");
    }

    [Fact]
    public void KeepTargetReportsSettingsConflict()
    {
        var route = Route(SyncTopology.OneToMany, ["phone"], ["tablet"]);
        route.MatchMode = JobMatchMode.Exact;
        route.ConflictPolicy = ConflictPolicy.KeepTarget;
        var source = Job("phone", "Movie", 1);
        source.Bitrate = 5_000_000;
        var target = Job("tablet", "Movie", 1);
        target.Id = 99;
        target.Bitrate = 1_000_000;

        var plan = Plan(route, source, target);

        var conflict = Assert.Single(plan.Actions, action => action.Type == PlanActionType.Conflict);
        Assert.Equal(99, conflict.ExistingJobId);
    }

    [Fact]
    public void CreateVariantAllowsDifferentSettingsForSameContent()
    {
        var route = Route(SyncTopology.OneToMany, ["phone"], ["tablet"]);
        route.MatchMode = JobMatchMode.Exact;
        route.ConflictPolicy = ConflictPolicy.CreateVariant;
        var source = Job("phone", "Movie", 1);
        source.Quality = "High";
        var target = Job("tablet", "Movie", 1);
        target.Quality = "Low";

        Assert.Equal(1, Plan(route, source, target).CreateCount);
    }

    [Fact]
    public void SourcePriorityAndBitratePoliciesResolveFanIn()
    {
        var route = Route(SyncTopology.ManyToOne, ["phone", "laptop"], ["tablet"]);
        route.ConflictPolicy = ConflictPolicy.PreferHigherBitrate;
        var low = Job("phone", "Movie", 1);
        low.Bitrate = 1_000_000;
        var high = Job("laptop", "Movie", 1);
        high.Bitrate = 8_000_000;

        var create = Assert.Single(Plan(route, low, high).Actions, action => action.Type == PlanActionType.Create);

        Assert.Equal("laptop", create.SourceDeviceId);
        Assert.Equal(8_000_000, create.Job!.Bitrate);
    }

    [Fact]
    public void CreateVariantPreservesDistinctFanInSettings()
    {
        var route = Route(SyncTopology.ManyToOne, ["phone", "laptop"], ["tablet"]);
        route.ConflictPolicy = ConflictPolicy.CreateVariant;
        var low = Job("phone", "Movie", 1);
        low.Bitrate = 1_000_000;
        var high = Job("laptop", "Movie", 1);
        high.Bitrate = 8_000_000;

        var plan = Plan(route, low, high);

        Assert.Equal(2, plan.CreateCount);
        Assert.Contains(plan.Actions, action => action.Type == PlanActionType.Create && action.Job!.Bitrate == 1_000_000);
        Assert.Contains(plan.Actions, action => action.Type == PlanActionType.Create && action.Job!.Bitrate == 8_000_000);
    }

    [Fact]
    public void CreationCeilingTurnsExcessActionsIntoLimitWarnings()
    {
        var route = Route(SyncTopology.OneToMany, ["phone"], ["tablet"]);
        route.Safety.MaximumCreates = 1;
        route.Safety.MaximumMutations = 1;

        var plan = Plan(route, Job("phone", "One", 1), Job("phone", "Two", 2));

        Assert.Equal(1, plan.CreateCount);
        Assert.Single(plan.Actions, action => action.Type == PlanActionType.LimitExceeded);
    }

    [Fact]
    public void InvalidRoutesProduceWarningsInsteadOfMutations()
    {
        var route = Route(SyncTopology.OneToMany, ["missing"], ["tablet"]);

        var plan = new SyncPlanner().Build(new PlanningSnapshot
        {
            KnownDeviceIds = ["phone", "tablet"],
            Jobs = [Job("phone", "Movie", 1)],
        }, [route]);

        Assert.Empty(plan.Actions);
        Assert.NotEmpty(plan.Warnings);
    }

    [Fact]
    public void OverlappingRoutesDoNotPlanDuplicateTargetJobs()
    {
        var first = Route(SyncTopology.OneToMany, ["phone"], ["tablet"]);
        first.Id = "first";
        var second = Route(SyncTopology.OneToMany, ["laptop"], ["tablet"]);
        second.Id = "second";

        var plan = new SyncPlanner().Build(new PlanningSnapshot
        {
            KnownDeviceIds = ["phone", "tablet", "laptop"],
            Jobs = [Job("phone", "Movie", 1), Job("laptop", "Movie", 1)],
        }, [first, second]);

        Assert.Equal(1, plan.CreateCount);
        Assert.Contains(plan.Actions, action => action.Reason.Contains("earlier route"));
    }

    [Fact]
    public void InvalidRegularExpressionIsReportedAsRouteWarning()
    {
        var route = Route(SyncTopology.OneToMany, ["phone"], ["tablet"]);
        route.Filter.PatternsAreRegularExpressions = true;
        route.Filter.IncludeNamePattern = "[";

        var plan = Plan(route, Job("phone", "Movie", 1));

        Assert.Empty(plan.Actions);
        Assert.Contains(plan.Warnings, warning => warning.Contains("regular expression"));
    }

    [Fact]
    public void ManagedExactOnlyCreatesDownloads()
    {
        var route = Route(SyncTopology.OneToMany, ["phone"], ["tablet"]);
        route.ReconciliationMode = ReconciliationMode.ManagedExact;

        var plan = Plan(route, Job("phone", "Movie", 1));

        Assert.DoesNotContain(plan.Actions, action => action.Type == PlanActionType.DeleteManaged);
        Assert.Contains(plan.Warnings, warning => warning.Contains("cleanup is not available", StringComparison.OrdinalIgnoreCase));
    }

    [Fact]
    public void SlowNamePatternsSkipOnlyTheirOwnRoute()
    {
        var slow = Route(SyncTopology.OneToMany, ["phone"], ["tablet"]);
        slow.Filter.PatternsAreRegularExpressions = true;
        slow.Filter.IncludeNamePattern = "^(a+)+$";
        var healthy = Route(SyncTopology.OneToMany, ["phone"], ["laptop"]);

        var plan = Plan([slow, healthy], Job("phone", new string('a', 10_000) + "!", 1));

        Assert.Contains("too long", Assert.Single(plan.Warnings));
        Assert.Equal("laptop", Assert.Single(plan.Actions).TargetDeviceId);
    }

    [Fact]
    public void AutomaticSelectionsForDifferentLibrariesAreCopiedSeparately()
    {
        var movies = new DownloadJob { TargetId = "phone", Category = "Latest", ParentId = 3 };
        var series = new DownloadJob { TargetId = "phone", Category = "Latest", ParentId = 5 };

        Assert.Equal(2, Plan(Route(SyncTopology.OneToMany, ["phone"], ["tablet"]), movies, series).CreateCount);
    }

    [Fact]
    public void JobsWithoutContentAreSkipped()
    {
        var plan = Plan(Route(SyncTopology.OneToMany, ["phone"], ["tablet"]), new DownloadJob { TargetId = "phone" });

        Assert.Equal(PlanActionType.SkipFiltered, Assert.Single(plan.Actions).Type);
    }

    [Fact]
    public void UnknownDevicesOnlyDisableTheirOwnConnections()
    {
        var plan = Plan(Route(SyncTopology.OneToMany, ["phone"], ["tablet", "retired"]), Job("phone", "Movie", 1));

        Assert.Equal("tablet", Assert.Single(plan.Actions).TargetDeviceId);
        Assert.Contains("'retired' was not found", Assert.Single(plan.Warnings));
    }

    [Fact]
    public void NothingIsPlannedWhenEmbyReportsNoDevices()
    {
        var plan = new SyncPlanner().Build(
            new PlanningSnapshot { Jobs = [Job("phone", "Movie", 1)] },
            [Route(SyncTopology.OneToMany, ["phone"], ["tablet"])]);

        Assert.Empty(plan.Actions);
        Assert.Equal(2, plan.Warnings.Count);
    }

    [Fact]
    public void DryRunRoutesDoNotHideTheSameJobFromLiveRoutes()
    {
        var dryRun = Route(SyncTopology.OneToMany, ["phone"], ["tablet"]);
        dryRun.Id = "dry";
        dryRun.Safety.DryRun = true;
        var live = Route(SyncTopology.OneToMany, ["phone"], ["tablet"]);
        live.Id = "live";

        var plan = Plan([dryRun, live], Job("phone", "Movie", 1));

        Assert.Equal("live", Assert.Single(plan.Actions, action => action.Type == PlanActionType.Create).RouteId);
        Assert.Equal("dry", Assert.Single(plan.Actions, action => action.Type == PlanActionType.SkipSuperseded).RouteId);
    }

    [Fact]
    public void JobsPlannedByAnEarlierRouteDoNotUseTheCreationLimit()
    {
        var first = Route(SyncTopology.OneToMany, ["phone"], ["tablet"]);
        first.Filter.IncludeNamePattern = "One";
        var second = Route(SyncTopology.OneToMany, ["phone"], ["tablet"]);
        second.Safety.MaximumCreates = 1;

        var plan = Plan([first, second], Job("phone", "One", 1), Job("phone", "Two", 2));

        Assert.Equal(2, plan.CreateCount);
        Assert.Equal(0, plan.LimitedCount);
    }

    [Fact]
    public void JobsOverOneRoutesLimitRemainAvailableToTheNextRoute()
    {
        var limited = Route(SyncTopology.OneToMany, ["phone"], ["tablet"]);
        limited.Id = "limited";
        limited.Safety.MaximumCreates = 0;
        var open = Route(SyncTopology.OneToMany, ["phone"], ["tablet"]);
        open.Id = "open";

        var plan = Plan([limited, open], Job("phone", "Movie", 1));

        Assert.Equal("open", Assert.Single(plan.Actions, action => action.Type == PlanActionType.Create).RouteId);
    }

    [Fact]
    public void ReportOnlyCreatesNothingForConflictingSources()
    {
        var route = Route(SyncTopology.ManyToOne, ["phone", "laptop"], ["tablet"]);
        route.ConflictPolicy = ConflictPolicy.ReportOnly;
        var low = Job("phone", "Movie", 1);
        low.Quality = "1500000";

        var plan = Plan(route, low, Job("laptop", "Movie", 1), Job("phone", "Other", 2));

        Assert.Equal("Other", Assert.Single(plan.Actions, action => action.Type == PlanActionType.Create).Job!.Name);
        Assert.Equal(2, plan.ConflictCount);
    }

    [Fact]
    public void UnselectedSourcesAreReported()
    {
        var plan = Plan(Route(SyncTopology.ManyToOne, ["phone", "laptop"], ["tablet"]), Job("phone", "Movie", 1), Job("laptop", "Movie", 1));

        Assert.Equal(1, plan.CreateCount);
        Assert.Equal("laptop", Assert.Single(plan.Actions, action => action.Type == PlanActionType.SkipSuperseded).SourceDeviceId);
    }

    [Fact]
    public void KeepTargetAcceptsAnySourceThatMatchesTheTarget()
    {
        var other = Job("phone", "Movie", 1);
        other.Quality = "1500000";

        var plan = Plan(
            Route(SyncTopology.ManyToOne, ["phone", "laptop"], ["tablet"]),
            other, Job("laptop", "Movie", 1), Job("tablet", "Movie", 1));

        Assert.Equal(0, plan.ConflictCount);
        Assert.Single(plan.Actions, action => action.Type == PlanActionType.SkipExisting);
    }

    [Fact]
    public void BitratePoliciesUnderstandEmbyQualityValues()
    {
        var route = Route(SyncTopology.ManyToOne, ["phone", "laptop"], ["tablet"]);
        route.ConflictPolicy = ConflictPolicy.PreferHigherBitrate;
        route.Filter.MinimumBitrate = 2_000_000;
        var low = Job("phone", "Movie", 1);
        low.Quality = "4000000";
        var high = Job("laptop", "Movie", 1);
        high.Quality = "original";
        var tooLow = Job("phone", "Other", 2);
        tooLow.Quality = "1500000";

        var plan = Plan(route, low, high, tooLow);

        Assert.Equal("original", Assert.Single(plan.Actions, action => action.Type == PlanActionType.Create).Job!.Quality);
        Assert.Equal("Other", Assert.Single(plan.Actions, action => action.Type == PlanActionType.SkipFiltered).Job!.Name);
    }

    [Theory]
    [InlineData(ConflictPolicy.PreferFirstSource, "phone")]
    [InlineData(ConflictPolicy.PreferNewestSource, "laptop")]
    [InlineData(ConflictPolicy.PreferHigherBitrate, "laptop")]
    [InlineData(ConflictPolicy.PreferLowerBitrate, "phone")]
    public void ConflictPoliciesChooseTheirSource(ConflictPolicy policy, string expectedSource)
    {
        var route = Route(SyncTopology.ManyToOne, ["phone", "laptop"], ["tablet"]);
        route.ConflictPolicy = policy;
        var older = Job("phone", "Movie", 1);
        older.Quality = "1500000";
        older.DateCreatedUtc = new DateTime(2025, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        var newer = Job("laptop", "Movie", 1);
        newer.Quality = "4000000";
        newer.DateCreatedUtc = new DateTime(2025, 1, 2, 0, 0, 0, DateTimeKind.Utc);

        var plan = Plan(route, older, newer);

        Assert.Equal(expectedSource, Assert.Single(plan.Actions, action => action.Type == PlanActionType.Create).SourceDeviceId);
    }

    [Theory]
    [InlineData(ConflictPolicy.CreateVariant, ConflictPolicy.CreateVariant, 2)]
    [InlineData(ConflictPolicy.CreateVariant, ConflictPolicy.KeepTarget, 1)]
    [InlineData(ConflictPolicy.KeepTarget, ConflictPolicy.CreateVariant, 1)]
    public void RoutesOnlyCombineVariantsWhenBothAllowThem(ConflictPolicy first, ConflictPolicy second, int expectedCreates)
    {
        var original = Route(SyncTopology.OneToMany, ["phone"], ["tablet"]);
        original.ConflictPolicy = first;
        var changed = Route(SyncTopology.OneToMany, ["phone"], ["tablet"]);
        changed.ConflictPolicy = second;
        changed.Transform.Quality = "original";

        var plan = Plan([original, changed], Job("phone", "Movie", 1));

        Assert.Equal(expectedCreates, plan.CreateCount);
        Assert.Equal(2 - expectedCreates, plan.ConflictCount);
    }

    [Fact]
    public void DriftIsReportedAsItsOwnActionType()
    {
        var route = Route(SyncTopology.OneToMany, ["phone"], ["tablet"]);
        route.ReconciliationMode = ReconciliationMode.ReportDrift;
        var target = Job("tablet", "Movie", 1);
        target.Quality = "original";

        var plan = Plan(route, Job("phone", "Movie", 1), target);

        Assert.Equal(PlanActionType.Drift, Assert.Single(plan.Actions).Type);
        Assert.Equal(1, plan.ConflictCount);
    }

    [Fact]
    public void JobsCreatedEarlierAreRecognizedAfterEmbyAdjustedThem()
    {
        var route = Route(SyncTopology.OneToMany, ["phone"], ["tablet"]);
        route.ConflictPolicy = ConflictPolicy.CreateVariant;
        route.Transform.SyncNewContent = true;
        var source = Job("phone", "Movie", 1);
        source.SyncNewContent = false;
        var requested = Assert.Single(Plan(route, source).Actions).Job!;
        var stored = Job("tablet", "Movie", 1);
        stored.Id = 7;
        stored.SyncNewContent = false;
        stored.Quality = "4000000";
        var snapshot = new PlanningSnapshot
        {
            KnownDeviceIds = ["phone", "tablet"],
            Jobs = [source, stored],
            ManagedJobs = [new ManagedJob { TargetDeviceId = "tablet", JobId = 7, Fingerprint = JobIdentity.Fingerprint(requested, JobMatchMode.Exact) }],
        };

        Assert.Equal(7, Assert.Single(new SyncPlanner().Build(snapshot, [route]).Actions, action => action.Type == PlanActionType.SkipExisting).ExistingJobId);

        snapshot.Jobs.Remove(stored);
        Assert.Equal(1, new SyncPlanner().Build(snapshot, [route]).CreateCount);
    }

    [Fact]
    public void LargeSnapshotsArePlannedQuickly()
    {
        var jobs = Enumerable.Range(1, 3_000).SelectMany(id => new[] { Job("phone", "Movie", id), Job("tablet", "Movie", id + 1_500) }).ToArray();
        var route = Route(SyncTopology.Bidirectional, ["phone"], ["tablet"]);
        route.Safety.MaximumCreates = route.Safety.MaximumMutations = int.MaxValue;
        var stopwatch = System.Diagnostics.Stopwatch.StartNew();

        Assert.Equal(3_000, Plan(route, jobs).CreateCount);

        // Comparing every pair of jobs takes minutes; indexed lookups take milliseconds.
        Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(5), stopwatch.Elapsed.ToString());
    }

    private static SyncPlan Plan(SyncRoute route, params DownloadJob[] jobs) => Plan([route], jobs);

    private static SyncPlan Plan(SyncRoute[] routes, params DownloadJob[] jobs) => new SyncPlanner().Build(new PlanningSnapshot
    {
        CapturedUtc = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc),
        KnownDeviceIds = ["phone", "tablet", "laptop"],
        Jobs = jobs,
    }, routes);

    private static SyncRoute Route(SyncTopology topology, string[] sources, string[] targets) => new SyncRoute
    {
        Id = "route",
        Name = "Route",
        Topology = topology,
        SourceDeviceIds = sources,
        TargetDeviceIds = targets,
    };

    private static DownloadJob Job(string device, string name, params long[] items) => new DownloadJob
    {
        TargetId = device,
        Name = name,
        RequestedItemIds = items,
        UserId = 10,
        Category = "Latest",
        UnwatchedOnly = true,
        SyncNewContent = true,
    };
}
