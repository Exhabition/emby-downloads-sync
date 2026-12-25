using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using EmbyDownloadsSync.Core.Domain;
using EmbyDownloadsSync.Core.Planning;
using EmbyDownloadsSync.Plugin.Configuration;
using EmbyDownloadsSync.Plugin.Persistence;
using MediaBrowser.Common.Extensions;
using MediaBrowser.Model.Logging;

namespace EmbyDownloadsSync.Plugin.Services;

internal sealed class SynchronizationService : IDisposable
{
    private const double SnapshotProgress = 25;
    private const double CompleteProgress = 100;

    // Emby's timer varies by a few milliseconds. Without tolerance, a route whose interval equals the task's
    // interval would be just too early every other time.
    private static readonly TimeSpan ScheduleTolerance = TimeSpan.FromSeconds(30);

    private readonly SemaphoreSlim executionLock = new SemaphoreSlim(1, 1);
    private readonly CancellationTokenSource shutdown = new CancellationTokenSource();
    private readonly PluginOptionsStore optionsStore;
    private readonly PluginRepository repository;
    private readonly IDeviceCatalog deviceCatalog;
    private readonly ISyncJobGateway gateway;
    private readonly ILogger logger;

    public SynchronizationService(
        PluginOptionsStore optionsStore,
        PluginRepository repository,
        IDeviceCatalog deviceCatalog,
        ISyncJobGateway gateway,
        ILogger logger)
    {
        this.optionsStore = optionsStore;
        this.repository = repository;
        this.deviceCatalog = deviceCatalog;
        this.gateway = gateway;
        this.logger = logger;
    }

    public async Task<SyncRunSummary?> RunScheduledAsync(IProgress<double> progress, CancellationToken cancellationToken)
    {
        using var cancellation = LinkToShutdown(cancellationToken);
        await executionLock.WaitAsync(cancellation.Token).ConfigureAwait(false);
        try
        {
            if (!optionsStore.Get().Enabled)
            {
                logger.Info("Skipped scheduled synchronization: {0}", "automatic runs are turned off in the plugin settings");
                return null;
            }

            var now = DateTime.UtcNow;
            var routes = repository.GetRoutes().Where(route => route.Enabled && IsDue(repository.GetLastRunUtc(route.Id), route.MinimumIntervalMinutes, now)).ToList();
            return routes.Count == 0 ? null : await RunAsync(routes, false, progress, cancellation.Token).ConfigureAwait(false);
        }
        finally
        {
            executionLock.Release();
        }
    }

    // Naming a route runs it even when it is disabled.
    public Task<SyncRunSummary> RunManualAsync(bool preview, string? routeId, CancellationToken cancellationToken) =>
        RunExclusiveAsync(() => SelectRoutes(routeId), preview, cancellationToken);

    public Task<SyncRunSummary> PreviewAsync(SyncRoute route, CancellationToken cancellationToken) =>
        RunExclusiveAsync(() => new[] { route }, true, cancellationToken);

    public void Dispose()
    {
        shutdown.Cancel();
        gateway.Dispose();
    }

    private async Task<SyncRunSummary> RunExclusiveAsync(Func<IList<SyncRoute>> selectRoutes, bool preview, CancellationToken cancellationToken)
    {
        using var cancellation = LinkToShutdown(cancellationToken);
        if (!await executionLock.WaitAsync(0, cancellation.Token).ConfigureAwait(false))
            throw new InvalidOperationException("Another synchronization run is active. Try again when it finishes.");
        try
        {
            return await RunAsync(selectRoutes(), preview, null, cancellation.Token).ConfigureAwait(false);
        }
        finally
        {
            executionLock.Release();
        }
    }

    private CancellationTokenSource LinkToShutdown(CancellationToken cancellationToken) =>
        CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, shutdown.Token);

    internal static bool IsDue(DateTime? lastRunUtc, int minimumIntervalMinutes, DateTime now) =>
        !(lastRunUtc?.AddMinutes(minimumIntervalMinutes) - ScheduleTolerance > now);

    private IList<SyncRoute> SelectRoutes(string? routeId)
    {
        if (!string.IsNullOrWhiteSpace(routeId))
            return new[] { repository.FindRoute(routeId!) ?? throw new ResourceNotFoundException($"Route '{routeId}' was not found.") };
        var enabled = repository.GetRoutes().Where(route => route.Enabled).ToList();
        return enabled.Count > 0 ? enabled : throw new InvalidOperationException("There are no active routes. Create or activate a route first.");
    }

    private async Task<SyncRunSummary> RunAsync(IList<SyncRoute> routes, bool preview, IProgress<double>? progress, CancellationToken cancellationToken)
    {
        var options = optionsStore.Get();
        var run = new SyncRunSummary
        {
            StartedUtc = DateTime.UtcNow,
            Preview = preview || options.DryRun || routes.All(route => route.Safety.DryRun),
        };
        IList<string> advancedRouteIds = Array.Empty<string>();
        List<ManagedJobRecord>? managedJobs = null;
        var deletedJobIds = new HashSet<long?>();
        try
        {
            var devices = deviceCatalog.GetDevices();
            var jobs = await gateway.GetJobsAsync(options.ApiKey, cancellationToken).ConfigureAwait(false);
            progress?.Report(SnapshotProgress);

            managedJobs = StillRelevant(repository.GetManagedJobs(), jobs);
            deletedJobIds.UnionWith(managedJobs.Select(managed => managed.JobId));
            deletedJobIds.ExceptWith(jobs.Select(job => job.Id));
            var plan = new SyncPlanner().Build(CreateSnapshot(run.StartedUtc, devices, jobs, managedJobs), routes);
            Describe(run, plan);

            if (!preview && !options.DryRun)
                await ApplyAsync(run, plan, routes, options.ApiKey, managedJobs, progress, cancellationToken).ConfigureAwait(false);

            if (!preview) advancedRouteIds = routes.Select(route => route.Id).ToList();
            run.Success = run.Failed == 0 && plan.Warnings.Count == 0;
            progress?.Report(CompleteProgress);
            return run;
        }
        catch (OperationCanceledException)
        {
            run.Messages.Add($"The run was cancelled after creating {run.Created} of {run.PlannedCreates} downloads.");
            throw;
        }
        catch (Exception exception)
        {
            run.Failed++;
            run.Messages.Add(exception.Message);
            throw;
        }
        finally
        {
            run.FinishedUtc = DateTime.UtcNow;
            foreach (var managed in managedJobs ?? new List<ManagedJobRecord>())
                if (!deletedJobIds.Contains(managed.JobId)) managed.LastSeenUtc = run.FinishedUtc;
            Log(run);
            repository.RecordRun(run, advancedRouteIds, managedJobs, options.RetainedRunCount);
        }
    }

    private async Task ApplyAsync(
        SyncRunSummary run,
        SyncPlan plan,
        IEnumerable<SyncRoute> routes,
        string apiKey,
        ICollection<ManagedJobRecord> managedJobs,
        IProgress<double>? progress,
        CancellationToken cancellationToken)
    {
        var routesById = routes.ToDictionary(route => route.Id, StringComparer.OrdinalIgnoreCase);
        var stoppedRouteIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var creates = plan.Actions.Where(action => action.Type == PlanActionType.Create).ToList();
        for (var index = 0; index < creates.Count; index++)
        {
            var action = creates[index];
            var route = routesById[action.RouteId];
            if (route.Safety.DryRun)
                run.DryRunSkipped++;
            else if (!stoppedRouteIds.Contains(route.Id) &&
                     !await TryCreateAsync(run, action, apiKey, managedJobs, cancellationToken).ConfigureAwait(false) &&
                     !route.Safety.ContinueOnError)
            {
                stoppedRouteIds.Add(route.Id);
                run.Messages.Add($"{route.Name}: stopped after the first error.");
            }

            progress?.Report(SnapshotProgress + ((CompleteProgress - SnapshotProgress) * (index + 1) / creates.Count));
        }
    }

    private async Task<bool> TryCreateAsync(
        SyncRunSummary run,
        PlanAction action,
        string apiKey,
        ICollection<ManagedJobRecord> managedJobs,
        CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var job = action.Job!;
        try
        {
            var jobId = await gateway.CreateJobAsync(apiKey, job, cancellationToken).ConfigureAwait(false);
            run.Created++;
            action.CreatedJobId = jobId;
            managedJobs.Add(new ManagedJobRecord
            {
                RouteId = action.RouteId,
                TargetDeviceId = action.TargetDeviceId,
                JobId = jobId,
                Fingerprint = JobIdentity.Fingerprint(job, JobMatchMode.Exact),
                CreatedUtc = DateTime.UtcNow,
            });
            return true;
        }
        catch (Exception exception) when (!cancellationToken.IsCancellationRequested)
        {
            run.Failed++;
            run.Messages.Add($"{action.RouteName}: could not create '{job.Name}' on {action.TargetDeviceId}. {exception.Message}");
            logger.ErrorException("Unable to create download job {0} on target {1}", exception, job.Name, action.TargetDeviceId);
            return false;
        }
    }

    private void Log(SyncRunSummary run)
    {
        logger.Info(
            "{0} finished: {1} planned, {2} created, {3} failed, {4} skipped, {5} conflicts, {6} over the limit",
            run.Preview ? "Preview" : "Run", run.PlannedCreates, run.Created, run.Failed, run.Skipped, run.Conflicts, run.Limited);
        foreach (var message in run.Messages) logger.Warn("{0}", message);
    }

    private static void Describe(SyncRunSummary run, SyncPlan plan)
    {
        run.Plan = plan;
        run.PlannedCreates = plan.CreateCount;
        run.Skipped = plan.SkippedCount;
        run.Conflicts = plan.ConflictCount;
        run.Limited = plan.LimitedCount;
        foreach (var warning in plan.Warnings) run.Messages.Add(warning);
    }

    private List<ManagedJobRecord> StillRelevant(IEnumerable<ManagedJobRecord> managedJobs, IEnumerable<DownloadJob> jobs)
    {
        var rememberingRouteIds = new HashSet<string>(
            repository.GetRoutes().Where(route => !route.RecreateDeleted).Select(route => route.Id),
            StringComparer.OrdinalIgnoreCase);
        var jobIds = new HashSet<long?>(jobs.Select(job => job.Id));
        var byExistence = managedJobs.Where(managed => managed.JobId.HasValue).ToLookup(managed => jobIds.Contains(managed.JobId));
        var latestDeletions = byExistence[false]
            .Where(managed => rememberingRouteIds.Contains(managed.RouteId))
            .GroupBy(managed => (Device: managed.TargetDeviceId.ToUpperInvariant(), managed.Fingerprint))
            .Select(copies => copies.OrderByDescending(LastKnownUtc).First());
        return byExistence[true].Concat(latestDeletions).ToList();
    }

    // Records from older versions have no LastSeenUtc.
    private static DateTime LastKnownUtc(ManagedJobRecord managed) =>
        managed.LastSeenUtc > managed.CreatedUtc ? managed.LastSeenUtc : managed.CreatedUtc;

    private static PlanningSnapshot CreateSnapshot(
        DateTime capturedUtc,
        IEnumerable<DeviceDescriptor> devices,
        IList<DownloadJob> jobs,
        IEnumerable<ManagedJobRecord> managedJobs) => new PlanningSnapshot
        {
            CapturedUtc = capturedUtc,
            KnownDeviceIds = devices.Select(device => device.Id).ToList(),
            Jobs = jobs,
            ManagedJobs = managedJobs.Select(managed => new ManagedJob
            {
                TargetDeviceId = managed.TargetDeviceId,
                JobId = managed.JobId!.Value,
                Fingerprint = managed.Fingerprint,
                LastSeenUtc = LastKnownUtc(managed),
            }).ToList(),
        };
}
