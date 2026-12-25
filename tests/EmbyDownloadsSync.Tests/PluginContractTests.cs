using System.Reflection.Metadata;
using System.Reflection.PortableExecutable;
using Emby.Web.GenericEdit.Validation;
using EmbyDownloadsSync.Plugin.Api;
using EmbyDownloadsSync.Plugin.Configuration;
using EmbyDownloadsSync.Plugin.Integration;
using EmbyDownloadsSync.Plugin.Tasks;
using EmbyDownloadsSync.Tests.Support;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Controller.Net;
using MediaBrowser.Controller.Plugins;
using MediaBrowser.Model.Dto;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Plugins.UI;
using MediaBrowser.Model.Services;
using MediaBrowser.Model.Tasks;
using MediaBrowser.Model.Users;

namespace EmbyDownloadsSync.Tests;

public sealed class PluginContractTests
{
    [Fact]
    public void PluginImplementsOfficialConfigurationAndUiContracts()
    {
        var type = typeof(EmbyDownloadsSync.Plugin.Plugin);
        Assert.True(typeof(BasePlugin).IsAssignableFrom(type));
        Assert.True(typeof(IHasUIPages).IsAssignableFrom(type));
        Assert.True(typeof(IHasPluginConfiguration).IsAssignableFrom(type));
    }

    [Fact]
    public void SettingsPageIsTheDefaultPluginConfigurationPage()
    {
        var pages = EmbyDownloadsSync.Plugin.Plugin.CreateUIPageControllers(new PluginInfo { Id = "plugin-id" }, null!, null!).ToArray();

        Assert.Equal("EmbyDownloadsSyncSettings", pages[0].PageInfo.Name);
        Assert.True(pages[0].PageInfo.IsMainConfigPage);
        Assert.Equal("EmbyDownloadsSyncDashboard", pages[1].PageInfo.Name);
        Assert.False(pages[1].PageInfo.IsMainConfigPage);
        Assert.Equal(pages[0].PageInfo.Name, pages.OrderBy(page => page.PageInfo.DisplayName, StringComparer.OrdinalIgnoreCase).First().PageInfo.Name);
    }

    [Fact]
    public void DiscoveryContractsArePublicAndConstructible()
    {
        Assert.True(typeof(IScheduledTask).IsAssignableFrom(typeof(SynchronizeDownloadsTask)));
        Assert.True(typeof(IServerEntryPoint).IsAssignableFrom(typeof(PluginEntryPoint)));
        Assert.True(typeof(IService).IsAssignableFrom(typeof(SyncApiService)));
        Assert.NotNull(typeof(PluginEntryPoint).GetConstructor(Type.EmptyTypes));
        Assert.NotNull(typeof(SyncApiService).GetConstructor(Type.EmptyTypes));
    }

    [Fact]
    public void ScheduledTaskDefaultsToFifteenMinutes()
    {
        var trigger = Assert.Single(new SynchronizeDownloadsTask().GetDefaultTriggers());
        Assert.Equal("IntervalTrigger", trigger.Type);
        Assert.Equal(TimeSpan.FromMinutes(15).Ticks, trigger.IntervalTicks);
    }

    [Fact]
    public void InvalidSettingsAreNotSaved()
    {
        using var directory = new TemporaryDirectory();
        var store = new PluginOptionsStore(new TestJsonSerializer(), NullLogger.Create(), directory.FullPath);

        Assert.Throws<ValidationException>(() => store.Set(new PluginOptions { HttpTimeoutSeconds = 2 }));

        Assert.Equal(30, store.Get().HttpTimeoutSeconds);
    }

    [Fact]
    public async Task EveryPageIsLimitedToAdministrators()
    {
        var pages = EmbyDownloadsSync.Plugin.Plugin.CreateUIPageControllers(new PluginInfo { Id = "plugin-id" }, null!, null!);

        foreach (var page in pages)
        {
            var security = Assert.IsAssignableFrom<IPluginPageSecurity>(page);
            await security.CheckIsUserAuthorised(new UserDto { Policy = new UserPolicy { IsAdministrator = true } }, null!);
            await Assert.ThrowsAsync<SecurityException>(() => security.CheckIsUserAuthorised(new UserDto { Policy = new UserPolicy() }, null!));
            await Assert.ThrowsAsync<SecurityException>(() => security.CheckIsUserAuthorised(null!, null!));
        }
    }

    [Fact]
    public void AsynchronousApiActionsReturnTasksOfObject()
    {
        // Emby answers 204 without a body when a task has a more specific result type.
        var asynchronousActions = typeof(SyncApiService).GetMethods().Where(method => typeof(Task).IsAssignableFrom(method.ReturnType)).ToArray();

        Assert.NotEmpty(asynchronousActions);
        Assert.All(asynchronousActions, method => Assert.Equal(typeof(Task<object>), method.ReturnType));
    }

    [Fact]
    public void EveryApiRequestRequiresAdministratorAuthentication()
    {
        var requestTypes = typeof(GetSyncRoutes).Assembly.GetExportedTypes()
            .Where(type => type.Namespace == typeof(GetSyncRoutes).Namespace && type.GetCustomAttributes(false).Any(attribute => attribute.GetType().Name == "RouteAttribute"))
            .ToArray();
        Assert.NotEmpty(requestTypes);
        Assert.All(requestTypes, type => Assert.Contains(type.GetCustomAttributes(false), attribute =>
            attribute is AuthenticatedAttribute authenticated && authenticated.Roles == "Admin"));
    }

    [Fact]
    public void DeployablePluginContainsCoreAndHasNoPluginOwnedReference()
    {
        var deployablePlugin = GetDeployablePluginPath();
        Assert.True(File.Exists(deployablePlugin));
        using var stream = File.OpenRead(deployablePlugin);
        using var reader = new PEReader(stream);
        var metadata = reader.GetMetadataReader();
        var references = metadata.AssemblyReferences.Select(handle => metadata.GetString(metadata.GetAssemblyReference(handle).Name)).ToArray();
        Assert.DoesNotContain("EmbyDownloadsSync.Core", references);
    }

    private static string GetDeployablePluginPath()
    {
        var configuration = new DirectoryInfo(AppContext.BaseDirectory).Parent!.Name;
        var root = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "../../../../.."));
        return Path.Combine(root, "src", "EmbyDownloadsSync.Plugin", "bin", configuration, "netstandard2.0", "deploy", "EmbyDownloadsSync.dll");
    }
}
