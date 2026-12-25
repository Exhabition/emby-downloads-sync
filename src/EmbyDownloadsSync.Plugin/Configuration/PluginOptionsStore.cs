using System.IO;
using MediaBrowser.Common;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Model.Logging;
using MediaBrowser.Model.Serialization;

namespace EmbyDownloadsSync.Plugin.Configuration;

internal sealed class PluginOptionsStore
{
    private readonly JsonFileStore<PluginOptions> store;

    public PluginOptionsStore(IApplicationHost applicationHost, ILogger logger)
        : this(applicationHost.Resolve<IJsonSerializer>(), logger, applicationHost.Resolve<IApplicationPaths>().PluginConfigurationsPath)
    {
    }

    internal PluginOptionsStore(IJsonSerializer serializer, ILogger logger, string directory) =>
        store = new JsonFileStore<PluginOptions>(serializer, logger, Path.Combine(directory, "EmbyDownloadsSync.json"));

    public PluginOptions Get() => store.Get();

    public void Set(PluginOptions options)
    {
        options.ValidateOrThrow();
        store.Set(options);
    }
}
