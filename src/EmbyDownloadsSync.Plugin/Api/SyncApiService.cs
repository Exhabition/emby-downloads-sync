using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using EmbyDownloadsSync.Core.Domain;
using EmbyDownloadsSync.Core.Planning;
using EmbyDownloadsSync.Plugin.Persistence;
using EmbyDownloadsSync.Plugin.Services;
using MediaBrowser.Common.Extensions;
using MediaBrowser.Model.Services;

namespace EmbyDownloadsSync.Plugin.Api;

// Emby answers 204 without a body unless asynchronous actions return Task<object>.
public sealed class SyncApiService : IService
{
    private readonly PluginRuntime runtime = Plugin.Instance.Runtime;

    public RouteCollection Get(GetSyncRoutes request) => new RouteCollection { Routes = runtime.Repository.GetRoutes() };

    public SyncRoute Post(SaveSyncRoute request)
    {
        if (request.Route == null) throw new ArgumentException("Route is required.");
        var errors = new RouteValidator().Validate(request.Route);
        if (errors.Count > 0) throw new ArgumentException(string.Join(" ", errors));
        runtime.Repository.SaveRoute(request.Route);
        return request.Route;
    }

    public SyncOperationResponse Delete(DeleteSyncRoute request)
    {
        if (!runtime.Repository.DeleteRoute(request.RouteId))
            throw new ResourceNotFoundException($"Route '{request.RouteId}' was not found.");
        return new SyncOperationResponse { Success = true, Message = "Route deleted." };
    }

    public List<DeviceDescriptor> Get(GetSyncDevices request) => runtime.DeviceCatalog.GetDevices().ToList();

    public List<SyncRunSummary> Get(GetSyncRuns request) => runtime.Repository.GetRuns().ToList();

    public async Task<object> Post(PreviewSynchronization request) =>
        await runtime.Synchronizer.RunManualAsync(true, request.RouteId, CancellationToken.None).ConfigureAwait(false);

    public async Task<object> Post(RunSynchronization request) =>
        await runtime.Synchronizer.RunManualAsync(false, request.RouteId, CancellationToken.None).ConfigureAwait(false);
}
