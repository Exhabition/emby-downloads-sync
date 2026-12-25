using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Controller.Net;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Plugins.UI;
using MediaBrowser.Model.Plugins.UI.Views;

namespace EmbyDownloadsSync.Plugin.UI.Infrastructure;

// Emby serves plugin pages to every signed-in user unless the page controller objects.
internal abstract class PluginPageControllerBase : IPluginUIPageController, IPluginPageSecurity
{
    protected PluginPageControllerBase(string pluginId) => PluginId = pluginId;

    public abstract PluginPageInfo PageInfo { get; }

    public string PluginId { get; }

    public virtual Task Initialize(CancellationToken token) => Task.CompletedTask;

    public abstract Task<IPluginUIView> CreateDefaultPageView();

    public Task CheckIsUserAuthorised(UserDto user, IPluginUIView requestedView) =>
        user?.Policy?.IsAdministrator == true
            ? Task.CompletedTask
            : throw new SecurityException("Only administrators can open Downloads Sync.");
}
