using EmbyDownloadsSync.Core.Domain;
using EmbyDownloadsSync.Plugin.Persistence;
using EmbyDownloadsSync.Tests.Support;

namespace EmbyDownloadsSync.Tests;

public sealed class PluginRepositoryTests : IDisposable
{
    private readonly TemporaryDirectory directory = new();

    public void Dispose() => directory.Dispose();

    [Fact]
    public void ReturnedPersistenceModelsCannotMutateTheRepositoryCache()
    {
        var repository = CreateRepository();
        repository.SaveRoute(Route("route", "Original"));

        var returnedRoute = Assert.Single(repository.GetRoutes());
        returnedRoute.Name = "Mutated";
        returnedRoute.TargetDeviceIds.Add("laptop");

        var storedRoute = Assert.Single(repository.GetRoutes());
        Assert.Equal("Original", storedRoute.Name);
        Assert.Equal(["tablet"], storedRoute.TargetDeviceIds);
    }

    [Fact]
    public void SavingAnExistingRouteKeepsItsPosition()
    {
        var repository = CreateRepository();
        repository.SaveRoute(Route("one", "One"));
        repository.SaveRoute(Route("two", "Two"));

        repository.SaveRoute(Route("ONE", "Renamed"));

        Assert.Equal(["Renamed", "Two"], CreateRepository().GetRoutes().Select(route => route.Name));
    }

    [Fact]
    public void DeletingARouteReportsWhetherItExisted()
    {
        var repository = CreateRepository();
        repository.SaveRoute(Route("one", "One"));

        Assert.True(repository.DeleteRoute("one"));
        Assert.False(repository.DeleteRoute("one"));
        Assert.Empty(CreateRepository().GetRoutes());
    }

    [Fact]
    public void ANewRouteDoesNotInheritTheScheduleOfADeletedRoute()
    {
        var repository = CreateRepository();
        repository.SaveRoute(Route("one", "One"));
        repository.RecordRun(new SyncRunSummary { StartedUtc = DateTime.UtcNow }, ["one"], null, 10);

        repository.DeleteRoute("ONE");
        repository.SaveRoute(Route("one", "Replacement"));

        Assert.Null(CreateRepository().GetLastRunUtc("one"));
        Assert.Single(repository.GetRuns());
    }

    [Fact]
    public void AFailedWriteDoesNotChangeWhatTheRepositoryReturns()
    {
        var repository = CreateRepository();
        repository.SaveRoute(Route("one", "One"));
        Directory.CreateDirectory(Path.Combine(directory.FullPath, "routes.json.tmp"));

        Assert.ThrowsAny<Exception>(() => repository.SaveRoute(Route("two", "Two")));

        Assert.Equal("One", Assert.Single(repository.GetRoutes()).Name);
    }

    [Fact]
    public void AnUnreadableFileIsSetAsideInsteadOfBlockingThePlugin()
    {
        File.WriteAllText(Path.Combine(directory.FullPath, "routes.json"), "{ not json");
        var repository = CreateRepository();

        Assert.Empty(repository.GetRoutes());
        repository.SaveRoute(Route("one", "One"));

        Assert.Single(CreateRepository().GetRoutes());
        Assert.Equal("{ not json", File.ReadAllText(Assert.Single(Directory.GetFiles(directory.FullPath, "routes.json.corrupt-*"))));
    }

    [Fact]
    public void HistoryIsBoundedAndOmitsUnchangedDownloads()
    {
        var repository = CreateRepository();
        for (var index = 1; index <= 3; index++)
        {
            repository.RecordRun(new SyncRunSummary
            {
                PlannedCreates = 1,
                Created = index,
                Skipped = 1,
                Plan = new SyncPlan
                {
                    Actions = [new PlanAction { Type = PlanActionType.Create }, new PlanAction { Type = PlanActionType.SkipExisting }],
                },
            }, [], null, 2);
        }

        var runs = CreateRepository().GetRuns();

        Assert.Equal([3, 2], runs.Select(run => run.Created));
        Assert.All(runs, run => Assert.Equal(PlanActionType.Create, Assert.Single(run.Plan!.Actions).Type));
        Assert.Equal(3, repository.GetLatestRun()!.Created);
    }

    [Fact]
    public void RepeatedIdleRunsUseOneHistoryEntry()
    {
        var repository = CreateRepository();
        repository.RecordRun(new SyncRunSummary { Success = true, PlannedCreates = 1, Created = 1 }, [], null, 50);
        repository.RecordRun(new SyncRunSummary { Success = true, Skipped = 1 }, [], null, 50);
        repository.RecordRun(new SyncRunSummary { Success = true, Skipped = 2 }, [], null, 50);
        repository.RecordRun(new SyncRunSummary { Messages = ["Emby is offline"], Failed = 1 }, [], null, 50);
        repository.RecordRun(new SyncRunSummary { Messages = ["The key was rejected"], Failed = 1 }, [], null, 50);

        Assert.Equal([0, 0, 2, 0], repository.GetRuns().Select(run => run.Skipped));
    }

    [Fact]
    public void RoutesAdvanceToTheStartOfTheRun()
    {
        var repository = CreateRepository();
        var started = new DateTime(2026, 1, 1, 12, 0, 0, DateTimeKind.Utc);

        repository.RecordRun(new SyncRunSummary { StartedUtc = started, FinishedUtc = started.AddMinutes(5) }, ["one"], null, 10);

        Assert.Equal(started, CreateRepository().GetLastRunUtc("one"));
        Assert.Null(repository.GetLastRunUtc("two"));
    }

    private PluginRepository CreateRepository() => new(new TestJsonSerializer(), NullLogger.Create(), directory.FullPath);

    private static SyncRoute Route(string id, string name) => new()
    {
        Id = id,
        Name = name,
        SourceDeviceIds = ["phone"],
        TargetDeviceIds = ["tablet"],
    };
}
