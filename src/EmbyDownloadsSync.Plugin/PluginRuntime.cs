using System;
using System.IO;
using EmbyDownloadsSync.Plugin.Configuration;
using EmbyDownloadsSync.Plugin.Persistence;
using EmbyDownloadsSync.Plugin.Services;
using MediaBrowser.Common;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Devices;
using MediaBrowser.Controller.Library;
using MediaBrowser.Model.Logging;
using MediaBrowser.Model.Serialization;

namespace EmbyDownloadsSync.Plugin;

// Emby creates pages, tasks, and API services itself, so they reach their dependencies through this object.
internal sealed class PluginRuntime : IDisposable
{
    public PluginRuntime(IServerApplicationHost applicationHost, PluginOptionsStore optionsStore, ILogger logger, string dataFolderPath)
    {
        Directory.CreateDirectory(dataFolderPath);
        var serializer = applicationHost.Resolve<IJsonSerializer>();
        Logger = logger;
        OptionsStore = optionsStore;
        Repository = new PluginRepository(serializer, logger, dataFolderPath);
        DeviceCatalog = new EmbyDeviceCatalog(applicationHost.Resolve<IDeviceManager>());
        UserCatalog = new EmbyUserCatalog(applicationHost.Resolve<IUserManager>());
        Synchronizer = new SynchronizationService(
            optionsStore,
            Repository,
            DeviceCatalog,
            new EmbySyncJobGateway(applicationHost, serializer, () => TimeSpan.FromSeconds(Math.Max(1, optionsStore.Get().HttpTimeoutSeconds))),
            logger);
    }

    public ILogger Logger { get; }

    public PluginOptionsStore OptionsStore { get; }

    public PluginRepository Repository { get; }

    public IDeviceCatalog DeviceCatalog { get; }

    public IUserCatalog UserCatalog { get; }

    public SynchronizationService Synchronizer { get; }

    public void Dispose() => Synchronizer.Dispose();
}
