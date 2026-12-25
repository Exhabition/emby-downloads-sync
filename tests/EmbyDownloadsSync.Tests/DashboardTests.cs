using Emby.Web.GenericEdit;
using Emby.Web.GenericEdit.Editors;
using Emby.Web.GenericEdit.Elements;
using EmbyDownloadsSync.Core.Domain;
using EmbyDownloadsSync.Plugin.Persistence;
using EmbyDownloadsSync.Plugin.Services;
using EmbyDownloadsSync.Plugin.UI.Dashboard;
using EmbyDownloadsSync.Tests.Support;

namespace EmbyDownloadsSync.Tests;

public sealed class DashboardTests
{
    private static readonly DeviceDirectory Devices = Directory(
        new DeviceDescriptor { Id = "phone-id", Name = "Phone", AppName = "Emby for Android", LastUserName = "Sam" },
        new DeviceDescriptor { Id = "tablet-id", Name = "Tablet" });

    [Fact]
    public void AdvancedFieldsAreHiddenUntilRequested()
    {
        var root = ((EditObjectContainer)new DashboardPageOptions().CreateEditContainer()).EditorRoot;
        var toggleIndex = Array.FindIndex(root.EditorItems, editor => editor.Name == nameof(DashboardPageOptions.ShowAdvanced));
        var conditionalIds = root.PropertyConditions
            .Where(condition => condition.TargetPropertyId == nameof(DashboardPageOptions.ShowAdvanced))
            .Select(condition => condition.AffectedPropertyId);

        Assert.False(new DashboardPageOptions().ShowAdvanced);
        Assert.Equal(root.EditorItems.Skip(toggleIndex + 1).Select(editor => editor.Id), conditionalIds);
    }

    [Fact]
    public void EverySelectFieldHasAnOptionsProperty()
    {
        var root = ((EditObjectContainer)new DashboardPageOptions().CreateEditContainer()).EditorRoot;

        Assert.All(
            root.EditorItems.OfType<EditorSelectBase>().Where(editor => editor.ItemsSourceId != null),
            editor => Assert.NotNull(typeof(DashboardPageOptions).GetProperty(editor.ItemsSourceId)));
    }

    [Fact]
    public void EveryButtonSendsAKnownCommand()
    {
        var form = new DashboardPageOptions();
        var buttons = typeof(DashboardPageOptions).GetProperties()
            .Where(property => property.PropertyType == typeof(ButtonItem))
            .Select(property => property.GetValue(form))
            .OfType<ButtonItem>();

        Assert.All(buttons, button => Assert.True(Enum.TryParse<DashboardCommand>(button.CommandId, out _), button.CommandId));
    }

    [Fact]
    public void RouteButtonsCarryTheRouteAsItemData()
    {
        var row = DashboardPageView.ToRow(new SyncRoute { Id = "route-id" }, Devices);

        Assert.Equal(("SelectRoute", "route-id"), (row.Button1.Data1, row.Button1.Data2));
        Assert.Equal(("ToggleRoute", "route-id"), (row.Toggle.Data1, row.Toggle.Data2));
    }

    [Fact]
    public void AnUnchangedFormPreservesTheRoute()
    {
        var original = new SyncRoute
        {
            Id = "route",
            Name = "Everything",
            Enabled = false,
            Topology = SyncTopology.Mesh,
            SourceDeviceIds = ["phone-id"],
            TargetDeviceIds = ["tablet-id"],
            MatchMode = JobMatchMode.ContentAndUser,
            ConflictPolicy = ConflictPolicy.CreateVariant,
            ReconciliationMode = ReconciliationMode.ReportDrift,
            MinimumIntervalMinutes = 60,
            RecreateDeleted = false,
            Filter = new JobFilter
            {
                IncludeNamePattern = "A*",
                ExcludeNamePattern = "B*",
                PatternsAreRegularExpressions = true,
                IncludedStatuses = ["Queued"],
                ExcludedStatuses = [],
                IncludedItemIds = [1, 2],
                ExcludedItemIds = [3],
                UserId = 4,
                Category = "Latest",
                UnwatchedOnly = true,
                SyncNewContent = false,
                Quality = "original",
                Profile = "tv",
                Container = "mkv",
                VideoCodec = "h264",
                AudioCodec = "aac",
                MinimumBitrate = 1,
                MaximumBitrate = 2,
                MinimumItemLimit = 3,
                MaximumItemLimit = 4,
                MaximumAgeDays = 5,
            },
            Transform = new JobTransform
            {
                UserId = 6,
                OverrideUserId = true,
                UnwatchedOnly = false,
                SyncNewContent = true,
                ItemLimit = 7,
                Bitrate = 8,
                Quality = "custom",
                Profile = "mobile",
                Container = "mp4",
                VideoCodec = "hevc",
                AudioCodec = "ac3",
            },
            Safety = new RouteSafety { DryRun = true, MaximumCreates = 9, MaximumDeletes = 10, MaximumMutations = 11, ContinueOnError = false },
        };
        var serializer = new TestJsonSerializer();
        var expected = serializer.SerializeToString(original);
        var form = new DashboardPageOptions();
        RouteForm.Fill(form, original, Devices);
        var saved = serializer.DeserializeFromString<SyncRoute>(expected);

        RouteForm.Apply(form, saved, Devices);

        Assert.Equal(expected, serializer.SerializeToString(saved));
    }

    [Fact]
    public void TheCreationLimitAlsoRaisesTheMutationLimit()
    {
        var route = new SyncRoute();
        var form = new DashboardPageOptions();
        RouteForm.Fill(form, route, Devices);
        form.MaximumCreates = 500;

        RouteForm.Apply(form, route, Devices);

        Assert.Equal(500, route.Safety.MaximumMutations);
    }

    [Fact]
    public void CustomConnectionsAcceptDeviceNamesAndIds()
    {
        var route = new SyncRoute();
        var form = new DashboardPageOptions { Topology = nameof(SyncTopology.Explicit), ExplicitEdges = "Phone > tablet-id\r\n\r\nTABLET>phone-id\n" };

        RouteForm.Apply(form, route, Devices);

        Assert.Equal(
            [("phone-id", "tablet-id"), ("tablet-id", "phone-id")],
            route.ExplicitEdges.Select(edge => (edge.SourceDeviceId, edge.TargetDeviceId)));
        RouteForm.Fill(form, route, Devices);
        Assert.Equal("Phone > Tablet\nTablet > Phone", form.ExplicitEdges);
        Assert.Equal("Phone → Tablet, Tablet → Phone", DashboardPageView.DescribeConnections(route, Devices));
    }

    [Fact]
    public void CustomConnectionsSurviveDeviceNamesThatContainTheSeparator()
    {
        var devices = Directory(
            new DeviceDescriptor { Id = "odd-id", Name = "Living room > TV" },
            new DeviceDescriptor { Id = "tablet-id", Name = "Tablet" });
        var route = new SyncRoute { Topology = SyncTopology.Explicit, ExplicitEdges = [new DeviceEdge { SourceDeviceId = "odd-id", TargetDeviceId = "tablet-id" }] };
        var form = new DashboardPageOptions();
        RouteForm.Fill(form, route, devices);

        RouteForm.Apply(form, route, devices);

        Assert.Equal("odd-id", Assert.Single(route.ExplicitEdges).SourceDeviceId);
    }

    [Theory]
    [InlineData("Phone > Toaster", "Toaster")]
    [InlineData("Phone, Tablet", "one connection per line")]
    public void InvalidConnectionsAreExplained(string text, string expectedMessage)
    {
        var form = new DashboardPageOptions { Topology = nameof(SyncTopology.Explicit), ExplicitEdges = text };

        Assert.Contains(expectedMessage, Assert.Throws<FormatException>(() => RouteForm.Apply(form, new SyncRoute(), Devices)).Message);
    }

    [Fact]
    public void DeviceChoicesDescribeDevicesAndKeepUnavailableOnes()
    {
        var devices = new DeviceDirectory(
            [
                new DeviceDescriptor { Id = "a", Name = "TV", AppName = "Emby for LG", LastUserName = "Sam" },
                new DeviceDescriptor { Id = "b", Name = "TV" },
            ],
            [new SyncRoute { SourceDeviceIds = ["A"], TargetDeviceIds = ["retired"] }]);

        Assert.Equal(["retired · not available", "TV (a) · Emby for LG, Sam", "TV (b)"], devices.ToSelectOptions().Select(option => option.Name));
        Assert.Equal("a", devices.ResolveId("tv (A)"));
    }

    [Fact]
    public void ResultsShowMessagesAndAffectedDownloads()
    {
        var run = new SyncRunSummary
        {
            Preview = true,
            PlannedCreates = 1,
            Skipped = 4,
            Conflicts = 1,
            Messages = ["Route: something is off"],
            Plan = new SyncPlan
            {
                Actions =
                [
                    Action(PlanActionType.Create, "Alpha"),
                    Action(PlanActionType.Conflict, "Beta"),
                    Action(PlanActionType.SkipExisting, "Gamma"),
                ],
            },
        };

        var rows = RunPresenter.ToRows(run, Devices);

        Assert.Equal(["Preview: 1 download would be created, 1 skipped because settings differ.", "Alpha", "Beta"], rows.Select(row => row.PrimaryText));
        Assert.Equal("Phone → Tablet · Would be created", rows[1].SecondaryText);
        Assert.Equal("Route: something is off", RunPresenter.ToMessages(run).Text);
        Assert.False(RunPresenter.ToMessages(null).IsVisible);
    }

    [Fact]
    public void NamesFromOtherUsersCannotContainMarkup()
    {
        const string script = "<img src=\"x\" onerror=alert(1)>";
        var devices = Directory(new DeviceDescriptor { Id = "phone-id", Name = script, AppName = script, LastUserName = script });
        var route = new SyncRoute { Name = script, SourceDeviceIds = ["phone-id"], TargetDeviceIds = [script] };
        var run = new SyncRunSummary { Messages = [script], Plan = new SyncPlan { Actions = [Action(PlanActionType.Create, script)] } };
        var row = DashboardPageView.ToRow(route, devices);

        var texts = devices.ToSelectOptions().SelectMany(option => new[] { option.Name, option.ShortName, option.ToolTip })
            .Concat(RunPresenter.ToRows(run, devices).SelectMany(item => new[] { item.PrimaryText, item.SecondaryText }))
            .Concat([row.PrimaryText, row.SecondaryText, RunPresenter.ToMessages(run).Text]);

        Assert.All(texts, text => Assert.DoesNotContain(text, character => "<>\"".Contains(character)));
        Assert.Equal("phone-id", Assert.Single(devices.ToSelectOptions()).Value);
    }

    [Fact]
    public void LongResultsAreTruncatedVisibly()
    {
        var run = new SyncRunSummary { Plan = new SyncPlan { Actions = Enumerable.Range(0, 60).Select(index => Action(PlanActionType.Create, $"Item {index}")).ToList() } };

        var rows = RunPresenter.ToRows(run, Devices);

        Assert.Equal("10 more not shown", rows[^1].PrimaryText);
        Assert.Equal(52, rows.Count);
    }

    private static PlanAction Action(PlanActionType type, string name) => new()
    {
        Type = type,
        SourceDeviceId = "phone-id",
        TargetDeviceId = "tablet-id",
        Job = new DownloadJob { Name = name },
    };

    private static DeviceDirectory Directory(params DeviceDescriptor[] devices) => new(devices, []);
}
