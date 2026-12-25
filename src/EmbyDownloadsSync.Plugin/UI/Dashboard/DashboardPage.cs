using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Emby.Web.GenericEdit.Common;
using Emby.Web.GenericEdit.Elements;
using Emby.Web.GenericEdit.Elements.List;
using EmbyDownloadsSync.Core.Domain;
using EmbyDownloadsSync.Core.Planning;
using EmbyDownloadsSync.Plugin.Persistence;
using EmbyDownloadsSync.Plugin.Services;
using EmbyDownloadsSync.Plugin.UI.Infrastructure;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Plugins.UI.Views;

namespace EmbyDownloadsSync.Plugin.UI.Dashboard;

internal sealed class DashboardPageController : PluginPageControllerBase
{
    private readonly PluginRuntime runtime;

    public DashboardPageController(PluginInfo pluginInfo, PluginRuntime runtime) : base(pluginInfo.Id)
    {
        this.runtime = runtime;
        PageInfo = new PluginPageInfo
        {
            Name = "EmbyDownloadsSyncDashboard",
            DisplayName = "Downloads Sync",
            EnableInMainMenu = true,
            IsMainConfigPage = false,
            MenuIcon = "sync",
        };
    }

    public override PluginPageInfo PageInfo { get; }

    public override Task<IPluginUIView> CreateDefaultPageView() =>
        Task.FromResult<IPluginUIView>(new DashboardPageView(PluginId, runtime));
}

// Emby replaces ContentData with the submitted form before every command.
internal sealed class DashboardPageView : PluginPageViewBase
{
    private readonly PluginRuntime runtime;

    public DashboardPageView(string pluginId, PluginRuntime runtime) : base(pluginId)
    {
        this.runtime = runtime;
        ContentData = new DashboardPageOptions();
        ShowSave = false;
        var devices = LoadDevices();
        StartNewRoute(devices);
        ShowOverview(devices);
    }

    private DashboardPageOptions Form => (DashboardPageOptions)ContentData;

    public override async Task<IPluginUIView> RunCommand(string itemId, string commandId, string data)
    {
        if (!Enum.TryParse(commandId, out DashboardCommand command))
            return await base.RunCommand(itemId, commandId, data).ConfigureAwait(false);

        var devices = LoadDevices();
        try
        {
            var message = await ExecuteAsync(command, itemId, devices).ConfigureAwait(false);
            ShowOverview(LoadDevices());
            if (message != null) Form.Status = message;
        }
        catch (Exception exception)
        {
            runtime.Logger.ErrorException("Downloads Sync dashboard command {0} failed", exception, commandId);
            ShowOverview(devices);
            Form.Status = CreateStatus(ItemStatus.Failed, exception.Message);
        }

        RaiseUIViewInfoChanged();
        return this;
    }

    private async Task<StatusItem?> ExecuteAsync(DashboardCommand command, string itemId, DeviceDirectory devices)
    {
        switch (command)
        {
            case DashboardCommand.NewRoute:
                StartNewRoute(devices);
                return CreateStatus(ItemStatus.None, "Fill in the new route, then preview or save it.");
            case DashboardCommand.SelectRoute:
                return EditRoute(FindRoute(itemId), devices);
            case DashboardCommand.ToggleRoute:
                return ToggleRoute(FindRoute(itemId));
            case DashboardCommand.DeleteRoute:
                return DeleteRoute(FindRoute(Form.RouteId), devices);
            case DashboardCommand.SaveRoute:
                return CreateStatus(ItemStatus.Succeeded, $"Saved {SaveRoute(devices).Name}.");
            case DashboardCommand.PreviewRoute:
                return CreateStatus(await runtime.Synchronizer.PreviewAsync(ReadRoute(devices), CancellationToken.None).ConfigureAwait(false));
            case DashboardCommand.ApplyRoute:
                return CreateStatus(await runtime.Synchronizer.RunManualAsync(false, SaveRoute(devices).Id, CancellationToken.None).ConfigureAwait(false));
            case DashboardCommand.PreviewAll:
                return CreateStatus(await runtime.Synchronizer.RunManualAsync(true, null, CancellationToken.None).ConfigureAwait(false));
            case DashboardCommand.ApplyAll:
                return CreateStatus(await runtime.Synchronizer.RunManualAsync(false, null, CancellationToken.None).ConfigureAwait(false));
            default:
                return null;
        }
    }

    private void StartNewRoute(DeviceDirectory devices)
    {
        var defaultLimit = runtime.OptionsStore.Get().DefaultMaximumCreates;
        var route = new SyncRoute { Name = string.Empty, Safety = { MaximumCreates = defaultLimit, MaximumMutations = defaultLimit } };
        Form.RouteId = string.Empty;
        RouteForm.Fill(Form, route, devices);
    }

    private StatusItem EditRoute(SyncRoute route, DeviceDirectory devices)
    {
        Form.RouteId = route.Id;
        RouteForm.Fill(Form, route, devices);
        return CreateStatus(ItemStatus.None, $"Editing {route.Name}. Changes take effect when you save.");
    }

    private StatusItem ToggleRoute(SyncRoute route)
    {
        route.Enabled = !route.Enabled;
        runtime.Repository.SaveRoute(route);
        if (IsEditing(route)) Form.RouteEnabled = route.Enabled;
        return CreateStatus(ItemStatus.Succeeded, route.Enabled ? $"{route.Name} is active." : $"{route.Name} is paused.");
    }

    private StatusItem DeleteRoute(SyncRoute route, DeviceDirectory devices)
    {
        runtime.Repository.DeleteRoute(route.Id);
        StartNewRoute(devices);
        return CreateStatus(ItemStatus.Succeeded, $"Deleted {route.Name}. Downloads it created were kept.");
    }

    private SyncRoute SaveRoute(DeviceDirectory devices)
    {
        var route = ReadRoute(devices);
        runtime.Repository.SaveRoute(route);
        Form.RouteId = route.Id;
        Form.RouteName = route.Name;
        return route;
    }

    private SyncRoute ReadRoute(DeviceDirectory devices)
    {
        var route = string.IsNullOrEmpty(Form.RouteId) ? new SyncRoute() : FindRoute(Form.RouteId);
        RouteForm.Apply(Form, route, devices);
        if (route.Name.Length == 0) route.Name = DescribeConnections(route, devices);
        var errors = new RouteValidator().Validate(route);
        if (errors.Count > 0) throw new InvalidOperationException(string.Join(" ", errors));
        return route;
    }

    private SyncRoute FindRoute(string routeId) =>
        runtime.Repository.FindRoute(routeId) ?? throw new InvalidOperationException("This route no longer exists. Select New route to start over.");

    private bool IsEditing(SyncRoute route) => string.Equals(Form.RouteId, route.Id, StringComparison.OrdinalIgnoreCase);

    private DeviceDirectory LoadDevices()
    {
        IList<DeviceDescriptor> devices;
        try
        {
            devices = runtime.DeviceCatalog.GetDevices();
        }
        catch (Exception exception)
        {
            runtime.Logger.ErrorException("Unable to load Emby download devices", exception);
            devices = Array.Empty<DeviceDescriptor>();
        }

        return new DeviceDirectory(devices, runtime.Repository.GetRoutes());
    }

    private void ShowOverview(DeviceDirectory devices)
    {
        var routes = runtime.Repository.GetRoutes();
        var users = runtime.UserCatalog.GetUsers()
            .Select(user => new EditorSelectOption(user.Id.ToString(CultureInfo.InvariantCulture), DisplayText.WithoutMarkup(user.Name)))
            .ToList();
        Form.DeviceOptions = devices.ToSelectOptions();
        Form.UserFilterOptions = users.Prepend(new EditorSelectOption(string.Empty, "Any user")).ToList();
        Form.UserOverrideOptions = users.Prepend(new EditorSelectOption(string.Empty, "Same user as the source")).ToList();
        Form.Routes = new GenericItemList(routes.Select(route => ToRow(route, devices)));
        var latestRun = runtime.Repository.GetLatestRun();
        Form.Results = RunPresenter.ToRows(latestRun, devices);
        Form.ResultMessages = RunPresenter.ToMessages(latestRun);
        var isSaved = !string.IsNullOrEmpty(Form.RouteId);
        Form.EditorCaption = new CaptionItem(isSaved ? "Edit route" : "New route");
        Form.DeleteRoute.IsVisible = isSaved;
        Form.Status = DescribeSetup(routes);
    }

    private StatusItem DescribeSetup(ICollection<SyncRoute> routes)
    {
        var options = runtime.OptionsStore.Get();
        var active = routes.Count(route => route.Enabled);
        if (string.IsNullOrWhiteSpace(options.ApiKey))
            return CreateStatus(ItemStatus.Warning, "Add an Emby API key first: open Plugins, then Emby Downloads Sync.");
        if (routes.Count == 0)
            return CreateStatus(ItemStatus.None, "No routes yet. Choose the devices below, then preview or save the route.");
        if (options.DryRun)
            return CreateStatus(ItemStatus.Warning, "Dry run is on, so no downloads are created. Turn it off in the plugin settings when the previews look right.");
        if (!options.Enabled)
            return CreateStatus(ItemStatus.Warning, "Automatic runs are off. Routes only run when you start them here.");
        return CreateStatus(ItemStatus.Succeeded, $"{active} of {routes.Count} routes active.");
    }

    internal static GenericListItem ToRow(SyncRoute route, DeviceDirectory devices) => new GenericListItem
    {
        Icon = IconNames.sync,
        Status = route.Enabled ? ItemStatus.Succeeded : ItemStatus.Unavailable,
        PrimaryText = DisplayText.WithoutMarkup(route.Name),
        SecondaryText = DisplayText.WithoutMarkup(string.Join(" · ", new[]
        {
            DescribeConnections(route, devices),
            route.Safety.DryRun ? "dry run" : string.Empty,
            route.Enabled ? string.Empty : "paused",
        }.Where(text => text.Length > 0))),
        Toggle = new ToggleButtonItem("Active")
        {
            CommandId = nameof(DashboardCommand.ToggleRoute),
            ItemData = route.Id,
            IsChecked = route.Enabled,
        },
        Button1 = new ButtonItem("Edit") { CommandId = nameof(DashboardCommand.SelectRoute), ItemData = route.Id },
    };

    internal static string DescribeConnections(SyncRoute route, DeviceDirectory devices)
    {
        string Names(IEnumerable<string> ids, string separator = ", ") =>
            string.Join(separator, ids.Distinct(StringComparer.OrdinalIgnoreCase).Select(devices.GetName));

        switch (route.Topology)
        {
            case SyncTopology.Bidirectional:
            case SyncTopology.Mesh:
                return Names(route.SourceDeviceIds.Concat(route.TargetDeviceIds), " ↔ ");
            case SyncTopology.Explicit:
                return string.Join(", ", route.ExplicitEdges.Select(edge => $"{devices.GetName(edge.SourceDeviceId)} → {devices.GetName(edge.TargetDeviceId)}"));
            default:
                return $"{Names(route.SourceDeviceIds)} → {Names(route.TargetDeviceIds)}";
        }
    }

    private static StatusItem CreateStatus(SyncRunSummary run) => CreateStatus(RunPresenter.GetStatus(run), RunPresenter.Summarize(run));

    private static StatusItem CreateStatus(ItemStatus status, string text) => new StatusItem("Synchronization", DisplayText.WithoutMarkup(text), status);
}
