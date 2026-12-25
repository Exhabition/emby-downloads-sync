using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using EmbyDownloadsSync.Core.Domain;
using EmbyDownloadsSync.Plugin.Configuration;
using MediaBrowser.Model.Logging;
using MediaBrowser.Model.Serialization;

namespace EmbyDownloadsSync.Plugin.Persistence;

internal sealed class PluginRepository
{
    private readonly object sync = new object();
    private readonly IJsonSerializer serializer;
    private readonly JsonFileStore<RouteCollection> routeStore;
    private readonly JsonFileStore<PluginState> stateStore;

    public PluginRepository(IJsonSerializer serializer, ILogger logger, string dataFolderPath)
    {
        this.serializer = serializer;
        routeStore = new JsonFileStore<RouteCollection>(serializer, logger, Path.Combine(dataFolderPath, "routes.json"));
        stateStore = new JsonFileStore<PluginState>(serializer, logger, Path.Combine(dataFolderPath, "state.json"));
    }

    public IList<SyncRoute> GetRoutes() => Clone(routeStore.Get()).Routes;

    public SyncRoute? FindRoute(string routeId) => GetRoutes().FirstOrDefault(route => HasId(route, routeId));

    public void SaveRoute(SyncRoute route)
    {
        lock (sync)
        {
            var routes = routeStore.Get().Routes.ToList();
            var index = routes.FindIndex(existing => HasId(existing, route.Id));
            if (index >= 0) routes[index] = Clone(route);
            else routes.Add(Clone(route));
            routeStore.Set(new RouteCollection { Routes = routes });
        }
    }

    public bool DeleteRoute(string routeId)
    {
        lock (sync)
        {
            var routes = routeStore.Get().Routes.ToList();
            if (routes.RemoveAll(route => HasId(route, routeId)) == 0) return false;
            routeStore.Set(new RouteCollection { Routes = routes });
            ForgetSchedule(routeId);
            return true;
        }
    }

    public IList<SyncRunSummary> GetRuns() => stateStore.Get().Runs.Select(Clone).ToList();

    public SyncRunSummary? GetLatestRun()
    {
        var latest = stateStore.Get().Runs.FirstOrDefault();
        return latest == null ? null : Clone(latest);
    }

    public DateTime? GetLastRunUtc(string routeId) =>
        stateStore.Get().LastRunByRoute.TryGetValue(routeId, out var lastRun) ? lastRun : (DateTime?)null;

    public IList<ManagedJobRecord> GetManagedJobs() => stateStore.Get().ManagedJobs.Select(Clone).ToList();

    // A repeated idle run replaces the previous one, so that scheduled runs do not push out earlier results.
    public void RecordRun(SyncRunSummary run, IEnumerable<string> advancedRouteIds, IEnumerable<ManagedJobRecord>? managedJobs, int retainedRuns)
    {
        lock (sync)
        {
            var state = stateStore.Get();
            var lastRunByRoute = new Dictionary<string, DateTime>(state.LastRunByRoute);
            foreach (var routeId in advancedRouteIds) lastRunByRoute[routeId] = run.StartedUtc;
            var earlierRuns = state.Runs.Count > 0 && IsRepeat(state.Runs[0], run) ? state.Runs.Skip(1) : state.Runs;
            stateStore.Set(new PluginState
            {
                LastRunByRoute = lastRunByRoute,
                Runs = new[] { ToHistory(run) }.Concat(earlierRuns).Take(retainedRuns).ToList(),
                ManagedJobs = managedJobs?.Select(Clone).ToList() ?? state.ManagedJobs,
            });
        }
    }

    private void ForgetSchedule(string routeId)
    {
        var state = stateStore.Get();
        var remaining = state.LastRunByRoute.Where(entry => !string.Equals(entry.Key, routeId, StringComparison.OrdinalIgnoreCase)).ToDictionary(entry => entry.Key, entry => entry.Value);
        if (remaining.Count < state.LastRunByRoute.Count)
            stateStore.Set(new PluginState { LastRunByRoute = remaining, Runs = state.Runs, ManagedJobs = state.ManagedJobs });
    }

    private static bool IsRepeat(SyncRunSummary previous, SyncRunSummary run) =>
        previous.PlannedCreates == 0 && run.PlannedCreates == 0 &&
        previous.Preview == run.Preview &&
        previous.Success == run.Success &&
        previous.Conflicts == run.Conflicts &&
        previous.Limited == run.Limited &&
        previous.Messages.SequenceEqual(run.Messages);

    // Skipped actions describe every unchanged download and would dominate the stored history.
    private SyncRunSummary ToHistory(SyncRunSummary run)
    {
        var history = Clone(run);
        if (history.Plan != null)
        {
            history.Plan.Actions = history.Plan.Actions.Where(action => !action.IsSkipped()).ToList();
        }

        return history;
    }

    private static bool HasId(SyncRoute route, string routeId) => string.Equals(route.Id, routeId, StringComparison.OrdinalIgnoreCase);

    private T Clone<T>(T value) where T : class =>
        serializer.DeserializeFromString<T>(serializer.SerializeToString(value))
        ?? throw new InvalidOperationException($"Unable to clone persisted {typeof(T).Name} data.");
}
