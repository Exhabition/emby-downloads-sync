using EmbyDownloadsSync.Core.Domain;
using EmbyDownloadsSync.Plugin.Configuration;
using EmbyDownloadsSync.Plugin.Persistence;
using EmbyDownloadsSync.Plugin.Services;
using EmbyDownloadsSync.Tests.Support;
using MediaBrowser.Common.Extensions;

namespace EmbyDownloadsSync.Tests;

public sealed class SynchronizationServiceTests : IDisposable
{
    private readonly TemporaryDirectory directory = new();
    private readonly FakeGateway gateway = new();
    private readonly PluginOptionsStore options;
    private readonly PluginRepository repository;
    private readonly SynchronizationService service;

    public SynchronizationServiceTests()
    {
        var serializer = new TestJsonSerializer();
        var logger = NullLogger.Create();
        options = new PluginOptionsStore(serializer, logger, directory.FullPath);
        options.Set(new PluginOptions { ApiKey = "key", DryRun = false });
        repository = new PluginRepository(serializer, logger, directory.FullPath);
        service = new SynchronizationService(options, repository, new FakeDevices(), gateway, logger);
    }

    public void Dispose()
    {
        service.Dispose();
        directory.Dispose();
    }

    [Fact]
    public async Task RepeatedRunsCreateEachJobOnce()
    {
        repository.SaveRoute(Route("one"));
        gateway.Add("phone", 1);
        gateway.Add("phone", 2);

        var first = await RunAsync();
        var second = await RunAsync();

        Assert.True(first.Success);
        Assert.Equal(2, first.Created);
        Assert.Equal(0, second.Created);
        Assert.Equal(2, second.Skipped);
    }

    [Fact]
    public async Task JobsThatEmbyAdjustsAreNotCreatedAgain()
    {
        var route = Route("one");
        route.ConflictPolicy = ConflictPolicy.CreateVariant;
        route.Transform.SyncNewContent = true;
        repository.SaveRoute(route);
        gateway.Add("phone", 1);
        gateway.AdjustCreatedJob = job => job.SyncNewContent = false;

        await RunAsync();
        var second = await RunAsync();

        Assert.Equal(0, second.Created);
        Assert.Single(repository.GetManagedJobs());
    }

    [Fact]
    public async Task RecordsOfDeletedJobsAreForgotten()
    {
        repository.SaveRoute(Route("one"));
        gateway.Add("phone", 1);
        await RunAsync();

        gateway.Jobs.Clear();
        await RunAsync();

        Assert.Empty(repository.GetManagedJobs());
    }

    [Theory]
    [InlineData(true, 1)]
    [InlineData(false, 0)]
    public async Task DeletedCopiesReturnOnlyWhenTheRouteAllowsIt(bool recreateDeleted, int expectedCreates)
    {
        var route = Route("one");
        route.RecreateDeleted = recreateDeleted;
        repository.SaveRoute(route);
        gateway.Add("phone", 1);
        await RunAsync();
        gateway.Jobs.RemoveAll(job => job.TargetId == "tablet");

        Assert.Equal(expectedCreates, (await RunAsync()).Created);
        gateway.Jobs.RemoveAll(job => job.TargetId == "tablet");
        Assert.Equal(expectedCreates, (await RunAsync()).Created);
    }

    [Fact]
    public async Task ARequestThatTheDeletedCopySatisfiedIsNotANewRequest()
    {
        var route = Route("one");
        route.RecreateDeleted = false;
        repository.SaveRoute(route);
        gateway.Add("phone", 1);
        await RunAsync();
        gateway.Add("phone", 1);
        gateway.Jobs[^1].DateCreatedUtc = DateTime.UtcNow;
        await RunAsync();

        gateway.Jobs.RemoveAll(job => job.TargetId == "tablet");

        Assert.Equal(0, (await RunAsync()).Created);
    }

    [Fact]
    public async Task ANewRequestCountsWhicheverSourceJobIsListedFirst()
    {
        var route = Route("one");
        route.RecreateDeleted = false;
        repository.SaveRoute(route);
        gateway.Add("phone", 1);
        gateway.Jobs[0].DateCreatedUtc = DateTime.UtcNow.AddDays(-1);
        await RunAsync();
        gateway.Jobs.RemoveAll(job => job.TargetId == "tablet");
        gateway.Add("phone", 1);
        gateway.Jobs[^1].DateCreatedUtc = DateTime.UtcNow.AddSeconds(1);

        Assert.Equal(1, (await RunAsync()).Created);
    }

    [Fact]
    public async Task PreviewingANewRequestDoesNotPreventItsCopy()
    {
        var route = Route("one");
        route.RecreateDeleted = false;
        repository.SaveRoute(route);
        gateway.Add("phone", 1);
        await RunAsync();
        gateway.Jobs.Clear();
        gateway.Add("phone", 1);
        gateway.Jobs[0].DateCreatedUtc = DateTime.UtcNow;

        await service.RunManualAsync(true, null, CancellationToken.None);

        Assert.Equal(1, (await RunAsync()).Created);
    }

    [Fact]
    public async Task CopiesMadeByThePluginAreNotNewRequests()
    {
        var route = Route("mesh");
        route.Topology = SyncTopology.Mesh;
        route.TargetDeviceIds = ["tablet", "laptop"];
        route.RecreateDeleted = false;
        repository.SaveRoute(route);
        gateway.Add("phone", 1);
        gateway.AdjustCreatedJob = job => job.DateCreatedUtc = DateTime.UtcNow.AddSeconds(5);
        await RunAsync();

        gateway.Jobs.RemoveAll(job => job.TargetId == "tablet");

        Assert.Equal(0, (await RunAsync()).Created);
    }

    [Fact]
    public async Task RememberedDeletionsDoNotAccumulate()
    {
        var route = Route("one");
        route.RecreateDeleted = false;
        repository.SaveRoute(route);
        for (var request = 1; request <= 5; request++)
        {
            gateway.Jobs.Clear();
            gateway.Add("phone", 1);
            gateway.Jobs[0].DateCreatedUtc = DateTime.UtcNow.AddSeconds(1);
            Assert.Equal(1, (await RunAsync()).Created);
        }

        gateway.Jobs.RemoveAll(job => job.TargetId == "tablet");
        gateway.Jobs[0].DateCreatedUtc = DateTime.UtcNow.AddHours(-1);

        Assert.Equal(0, (await RunAsync()).Created);
        Assert.Single(repository.GetManagedJobs());
    }

    [Fact]
    public async Task ANewRequestIsCopiedAfterAnEarlierCopyWasDeleted()
    {
        var route = Route("one");
        route.RecreateDeleted = false;
        repository.SaveRoute(route);
        gateway.Add("phone", 1);
        await RunAsync();
        gateway.Jobs.Clear();
        gateway.Add("phone", 1);
        gateway.Jobs[0].DateCreatedUtc = DateTime.UtcNow.AddSeconds(1);

        Assert.Equal(1, (await RunAsync()).Created);
    }

    [Theory]
    [InlineData(true, false)]
    [InlineData(false, true)]
    public async Task PreviewsAndDryRunsCreateNothing(bool preview, bool dryRun)
    {
        options.Set(new PluginOptions { ApiKey = "key", DryRun = dryRun });
        repository.SaveRoute(Route("one"));
        gateway.Add("phone", 1);

        var run = await service.RunManualAsync(preview, null, CancellationToken.None);

        Assert.True(run.Preview);
        Assert.Equal(1, run.PlannedCreates);
        Assert.Single(gateway.Jobs);
    }

    [Fact]
    public async Task RouteDryRunsHoldBackOnlyTheirOwnJobs()
    {
        var dry = Route("dry", target: "laptop");
        dry.Safety.DryRun = true;
        repository.SaveRoute(dry);
        repository.SaveRoute(Route("live"));
        gateway.Add("phone", 1);

        var run = await RunAsync();

        Assert.False(run.Preview);
        Assert.Equal(1, run.Created);
        Assert.Equal(1, run.DryRunSkipped);
        Assert.DoesNotContain(gateway.Jobs, job => job.TargetId == "laptop");
    }

    [Fact]
    public async Task StoppingAfterAnErrorDoesNotStopOtherRoutes()
    {
        var fragile = Route("fragile");
        fragile.Safety.ContinueOnError = false;
        repository.SaveRoute(fragile);
        repository.SaveRoute(Route("other", target: "laptop"));
        gateway.Add("phone", 1);
        gateway.Add("phone", 2);
        gateway.Fails = job => job.TargetId == "tablet";

        var run = await RunAsync();

        Assert.False(run.Success);
        Assert.Equal(1, run.Failed);
        Assert.Equal(2, run.Created);
        Assert.Contains(run.Messages, message => message.Contains("stopped after the first error"));
    }

    [Fact]
    public async Task NamingARouteRunsItEvenWhenItIsPaused()
    {
        var route = Route("paused");
        route.Enabled = false;
        repository.SaveRoute(route);
        gateway.Add("phone", 1);

        Assert.Equal(1, (await service.RunManualAsync(false, "paused", CancellationToken.None)).Created);
    }

    [Fact]
    public async Task UnsavedRoutesCanBePreviewed()
    {
        gateway.Add("phone", 1);

        Assert.Equal(1, (await service.PreviewAsync(Route("unsaved"), CancellationToken.None)).PlannedCreates);
        Assert.Empty(repository.GetRoutes());
    }

    [Fact]
    public async Task InvalidRequestsAreRejectedWithoutLeavingHistory()
    {
        await Assert.ThrowsAsync<ResourceNotFoundException>(() => service.RunManualAsync(true, "missing", CancellationToken.None));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.RunManualAsync(true, null, CancellationToken.None));

        Assert.Empty(repository.GetRuns());
    }

    [Theory]
    [InlineData(15 * 60, true)]
    [InlineData((15 * 60) - 0.01, true)]
    [InlineData(14 * 60, false)]
    public void RoutesAreDueDespiteSmallTimerVariations(double secondsSinceLastRun, bool expected)
    {
        var lastRun = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);

        Assert.Equal(expected, SynchronizationService.IsDue(lastRun, 15, lastRun.AddSeconds(secondsSinceLastRun)));
        Assert.True(SynchronizationService.IsDue(null, 15, lastRun));
    }

    [Fact]
    public async Task ScheduledRunsWaitForTheMinimumInterval()
    {
        repository.SaveRoute(Route("one"));

        Assert.NotNull(await RunScheduledAsync());
        Assert.Null(await RunScheduledAsync());

        Assert.Single(repository.GetRuns());
    }

    [Fact]
    public async Task TheAgeFilterCountsFromTheStartOfTheRun()
    {
        var route = Route("one");
        route.Filter.MaximumAgeDays = 1;
        repository.SaveRoute(route);
        gateway.Add("phone", 1);
        gateway.Jobs[0].DateCreatedUtc = DateTime.UtcNow.AddHours(-23);

        Assert.Equal(1, (await RunAsync()).Created);
    }

    [Fact]
    public async Task ScheduledRunsDoNothingWhenTurnedOff()
    {
        options.Set(new PluginOptions { ApiKey = "key", DryRun = false, Enabled = false });
        repository.SaveRoute(Route("one"));

        Assert.Null(await RunScheduledAsync());
        Assert.Empty(repository.GetRuns());
    }

    [Fact]
    public async Task PreviewsDoNotPostponeScheduledRuns()
    {
        repository.SaveRoute(Route("one"));

        await service.RunManualAsync(true, null, CancellationToken.None);

        Assert.NotNull(await RunScheduledAsync());
    }

    [Fact]
    public async Task ARunThatCannotReadJobsIsRecordedAndRetriedAtTheNextOpportunity()
    {
        repository.SaveRoute(Route("one"));
        gateway.ReadError = new InvalidOperationException("Emby is offline");

        await Assert.ThrowsAsync<InvalidOperationException>(RunScheduledAsync);

        var run = Assert.Single(repository.GetRuns());
        Assert.False(run.Success);
        Assert.Contains("Emby is offline", run.Messages);
        gateway.ReadError = null;
        Assert.NotNull(await RunScheduledAsync());
    }

    [Fact]
    public async Task CancellationKeepsTheRecordOfCreatedJobs()
    {
        repository.SaveRoute(Route("one"));
        gateway.Add("phone", 1);
        gateway.Add("phone", 2);
        using var cancellation = new CancellationTokenSource();
        gateway.AdjustCreatedJob = _ => cancellation.Cancel();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => service.RunManualAsync(false, null, cancellation.Token));

        var run = Assert.Single(repository.GetRuns());
        Assert.Equal(1, run.Created);
        Assert.Equal(0, run.Failed);
        Assert.Contains("cancelled after creating 1 of 2", Assert.Single(run.Messages));
        Assert.Single(repository.GetManagedJobs());
    }

    [Fact]
    public async Task OnlyOneManualRunIsActiveAtATime()
    {
        repository.SaveRoute(Route("one"));
        gateway.ReadGate = new TaskCompletionSource();
        var active = RunAsync();

        await Assert.ThrowsAsync<InvalidOperationException>(RunAsync);
        var scheduled = RunScheduledAsync();
        gateway.ReadGate.SetResult();

        Assert.True((await active).Success);
        Assert.Null(await scheduled);
    }

    private Task<SyncRunSummary> RunAsync() => service.RunManualAsync(false, null, CancellationToken.None);

    private Task<SyncRunSummary?> RunScheduledAsync() => service.RunScheduledAsync(new Progress<double>(), CancellationToken.None);

    private static SyncRoute Route(string id, string target = "tablet") => new()
    {
        Id = id,
        Name = id,
        SourceDeviceIds = ["phone"],
        TargetDeviceIds = [target],
    };

    private sealed class FakeDevices : IDeviceCatalog
    {
        public IList<DeviceDescriptor> GetDevices() => new[] { "phone", "tablet", "laptop" }.Select(id => new DeviceDescriptor { Id = id, Name = id }).ToList();
    }

    private sealed class FakeGateway : ISyncJobGateway
    {
        private long lastId;

        public List<DownloadJob> Jobs { get; } = [];

        public Action<DownloadJob> AdjustCreatedJob { get; set; } = _ => { };

        public Func<DownloadJob, bool> Fails { get; set; } = _ => false;

        public Exception? ReadError { get; set; }

        public TaskCompletionSource? ReadGate { get; set; }

        public void Add(string deviceId, long itemId) => Jobs.Add(new DownloadJob { Id = ++lastId, TargetId = deviceId, Name = $"Item {itemId}", RequestedItemIds = [itemId], UserId = 1 });

        public async Task<IList<DownloadJob>> GetJobsAsync(string apiKey, CancellationToken cancellationToken)
        {
            if (ReadGate != null) await ReadGate.Task;
            return ReadError == null ? Jobs.ToList() : throw ReadError;
        }

        public Task<long> CreateJobAsync(string apiKey, DownloadJob job, CancellationToken cancellationToken)
        {
            if (Fails(job)) throw new InvalidOperationException("Emby refused");
            var created = job.CopyTo(job.TargetId);
            created.Id = ++lastId;
            AdjustCreatedJob(created);
            Jobs.Add(created);
            return Task.FromResult(created.Id.Value);
        }

        public void Dispose()
        {
        }
    }
}
