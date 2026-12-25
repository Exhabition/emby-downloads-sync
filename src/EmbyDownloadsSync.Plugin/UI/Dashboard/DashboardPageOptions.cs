using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Linq;
using Emby.Web.GenericEdit;
using Emby.Web.GenericEdit.Common;
using Emby.Web.GenericEdit.Elements;
using Emby.Web.GenericEdit.Elements.List;
using EmbyDownloadsSync.Core.Domain;
using MediaBrowser.Model.Attributes;
using MediaBrowser.Model.Sync;

namespace EmbyDownloadsSync.Plugin.UI.Dashboard;

// Property order is page order. The web client sends the whole object back with every command, including hidden
// properties.
public sealed class DashboardPageOptions : EditableOptionsBase
{
    public override string EditorTitle => "Downloads Sync";
    public override string EditorDescription => "Copy downloads from one device to another. Pick the devices, preview the result, then save. Advanced settings add filters, overrides, and limits.";

    public StatusItem Status { get; set; } = new StatusItem("Synchronization", "Ready", ItemStatus.None);
    public ButtonItem PreviewAll { get; set; } = new ButtonItem("Preview active routes") { CommandId = nameof(DashboardCommand.PreviewAll), Icon = IconNames.preview };
    public ButtonItem ApplyAll { get; set; } = new ButtonItem("Run active routes")
    {
        CommandId = nameof(DashboardCommand.ApplyAll),
        Icon = IconNames.sync,
        ConfirmationPrompt = "Create the missing downloads for every active route now?",
    };
    public ButtonItem Refresh { get; set; } = new ButtonItem("Refresh") { CommandId = nameof(DashboardCommand.Refresh), Icon = IconNames.refresh };

    public CaptionItem RoutesCaption { get; set; } = new CaptionItem("Routes");
    public GenericItemList Routes { get; set; } = new GenericItemList();

    public CaptionItem ResultsCaption { get; set; } = new CaptionItem("Latest result");
    public LabelItem ResultMessages { get; set; } = new LabelItem();
    public GenericItemList Results { get; set; } = new GenericItemList();

    public CaptionItem EditorCaption { get; set; } = new CaptionItem("New route");

    [Browsable(false)]
    public string RouteId { get; set; } = string.Empty;

    [DisplayName("Name")]
    [Description("For example: Phone to tablet.")]
    public string RouteName { get; set; } = string.Empty;

    [DisplayName("Active")]
    [Description("Active routes run automatically and with Run active routes.")]
    public bool RouteEnabled { get; set; } = true;

    [DisplayName("Copy downloads from")]
    [SelectItemsSource(nameof(DeviceOptions))]
    [EditMultilSelect]
    [VisibleCondition(nameof(Topology), ValueCondition.IsNotEqual, nameof(SyncTopology.Explicit))]
    public string SourceDeviceIds { get; set; } = string.Empty;

    [DisplayName("Copy downloads to")]
    [SelectItemsSource(nameof(DeviceOptions))]
    [EditMultilSelect]
    [VisibleCondition(nameof(Topology), ValueCondition.IsNotEqual, nameof(SyncTopology.Explicit))]
    public string TargetDeviceIds { get; set; } = string.Empty;

    [DisplayName("Direction")]
    [SelectItemsSource(nameof(TopologyOptions))]
    [Required]
    public string Topology { get; set; } = nameof(SyncTopology.OneToMany);

    [DisplayName("Connections")]
    [Description("One connection per line, written as Phone > Tablet. Use device names or device IDs.")]
    [EditMultiline(6)]
    [VisibleCondition(nameof(Topology), ValueCondition.IsEqual, nameof(SyncTopology.Explicit))]
    public string ExplicitEdges { get; set; } = string.Empty;

    public ButtonItem SaveRoute { get; set; } = new ButtonItem("Save route") { CommandId = nameof(DashboardCommand.SaveRoute), Icon = IconNames.save };
    public ButtonItem PreviewRoute { get; set; } = new ButtonItem("Preview route") { CommandId = nameof(DashboardCommand.PreviewRoute), Icon = IconNames.preview };
    public ButtonItem ApplyRoute { get; set; } = new ButtonItem("Save and run")
    {
        CommandId = nameof(DashboardCommand.ApplyRoute),
        Icon = IconNames.sync,
        ConfirmationPrompt = "Save this route and create its missing downloads now?",
    };
    public ButtonItem NewRoute { get; set; } = new ButtonItem("New route") { CommandId = nameof(DashboardCommand.NewRoute), Icon = IconNames.add };
    public ButtonItem DeleteRoute { get; set; } = new ButtonItem("Delete route")
    {
        CommandId = nameof(DashboardCommand.DeleteRoute),
        Icon = IconNames.delete,
        ConfirmationPrompt = "Delete this route? Downloads it created are kept.",
        IsVisible = false,
    };

    [DisplayName("Show advanced settings")]
    [Description("Matching, filters, overrides, schedule, and limits.")]
    public bool ShowAdvanced { get; set; }

    [Advanced]
    public CaptionItem MatchingCaption { get; set; } = new CaptionItem("Matching");

    [Advanced]
    [DisplayName("A download already exists when the target has the")]
    public JobMatchMode MatchMode { get; set; } = JobMatchMode.Exact;

    [Advanced]
    [DisplayName("When settings differ for the same content")]
    [Description("Downloads that are already on a target are never changed or removed.")]
    public ConflictPolicy ConflictPolicy { get; set; } = ConflictPolicy.KeepTarget;

    [Advanced]
    [DisplayName("Copy again after deleting")]
    [Description("When you delete a copy from the target while the source still has the download, the next run creates it again. Turn this off to keep it deleted.")]
    public bool RecreateDeleted { get; set; } = true;

    [Advanced]
    public CaptionItem FilterCaption { get; set; } = new CaptionItem("Which downloads to copy");

    [Advanced]
    [DisplayName("Include names")]
    [Description("Use * and ? as wildcards, for example Star*. Leave empty for every download.")]
    public string IncludeNamePattern { get; set; } = string.Empty;

    [Advanced]
    [DisplayName("Exclude names")]
    public string ExcludeNamePattern { get; set; } = string.Empty;

    [Advanced]
    [DisplayName("Name patterns are regular expressions")]
    public bool PatternsAreRegularExpressions { get; set; }

    [Advanced]
    [DisplayName("Include statuses")]
    [Description("Leave empty for every status.")]
    [SelectItemsSource(nameof(StatusOptions))]
    [EditMultilSelect]
    public string IncludedStatuses { get; set; } = string.Empty;

    [Advanced]
    [DisplayName("Exclude statuses")]
    [SelectItemsSource(nameof(StatusOptions))]
    [EditMultilSelect]
    public string ExcludedStatuses { get; set; } = nameof(SyncJobStatus.Failed);

    [Advanced]
    [DisplayName("User")]
    [SelectItemsSource(nameof(UserFilterOptions))]
    public string UserIdFilter { get; set; } = string.Empty;

    [Advanced]
    [DisplayName("Automatic selection")]
    [Description("Limits the route to downloads that Emby fills automatically.")]
    [SelectItemsSource(nameof(CategoryOptions))]
    public string CategoryFilter { get; set; } = string.Empty;

    [Advanced]
    [DisplayName("Unwatched items only")]
    [TristateTrueText("Yes")]
    [TristateFalseText("No")]
    public bool? UnwatchedOnlyFilter { get; set; }

    [Advanced]
    [DisplayName("Downloads new items automatically")]
    [TristateTrueText("Yes")]
    [TristateFalseText("No")]
    public bool? SyncNewContentFilter { get; set; }

    [Advanced]
    [DisplayName("Quality")]
    [Description("Emby's quality value: original, custom, or a bitrate such as 4000000.")]
    public string QualityFilter { get; set; } = string.Empty;

    [Advanced]
    [DisplayName("Profile")]
    public string ProfileFilter { get; set; } = string.Empty;

    [Advanced]
    [DisplayName("Container")]
    public string ContainerFilter { get; set; } = string.Empty;

    [Advanced]
    [DisplayName("Video codec")]
    public string VideoCodecFilter { get; set; } = string.Empty;

    [Advanced]
    [DisplayName("Audio codec")]
    public string AudioCodecFilter { get; set; } = string.Empty;

    [Advanced]
    [DisplayName("Minimum bitrate")]
    [Description("Bits per second. 0 means no minimum.")]
    [MinValue(0)]
    public int MinimumBitrate { get; set; }

    [Advanced]
    [DisplayName("Maximum bitrate")]
    [Description("Bits per second. 0 means no maximum.")]
    [MinValue(0)]
    public int MaximumBitrate { get; set; }

    [Advanced]
    [DisplayName("Minimum item limit")]
    [Description("0 means no minimum.")]
    [MinValue(0)]
    public int MinimumItemLimit { get; set; }

    [Advanced]
    [DisplayName("Maximum item limit")]
    [Description("0 means no maximum.")]
    [MinValue(0)]
    public int MaximumItemLimit { get; set; }

    [Advanced]
    [DisplayName("Include item IDs")]
    [Description("Separate Emby item IDs with commas.")]
    public string IncludedItemIds { get; set; } = string.Empty;

    [Advanced]
    [DisplayName("Exclude item IDs")]
    [Description("Separate Emby item IDs with commas.")]
    public string ExcludedItemIds { get; set; } = string.Empty;

    [Advanced]
    [DisplayName("Maximum age in days")]
    [Description("Skips downloads that were requested earlier. 0 means no maximum.")]
    [MinValue(0)]
    public int MaximumAgeDays { get; set; }

    [Advanced]
    public CaptionItem OverrideCaption { get; set; } = new CaptionItem("Settings to change on the copy");

    [Advanced]
    [DisplayName("User")]
    [SelectItemsSource(nameof(UserOverrideOptions))]
    public string OverrideUserId { get; set; } = string.Empty;

    [Advanced]
    [DisplayName("Unwatched items only")]
    [TristateTrueText("Yes")]
    [TristateFalseText("No")]
    public bool? OverrideUnwatchedOnly { get; set; }

    [Advanced]
    [DisplayName("Download new items automatically")]
    [TristateTrueText("Yes")]
    [TristateFalseText("No")]
    public bool? OverrideSyncNewContent { get; set; }

    [Advanced]
    [DisplayName("Item limit")]
    [Description("0 keeps the source's limit.")]
    [MinValue(0)]
    public int OverrideItemLimit { get; set; }

    [Advanced]
    [DisplayName("Quality")]
    [Description("Emby's quality value: original, custom, or a bitrate such as 4000000. Leave empty to keep the source's quality.")]
    public string OverrideQuality { get; set; } = string.Empty;

    [Advanced]
    [DisplayName("Bitrate")]
    [Description("Bits per second. 0 keeps the source's bitrate.")]
    [MinValue(0)]
    public int OverrideBitrate { get; set; }

    [Advanced]
    [DisplayName("Profile")]
    public string OverrideProfile { get; set; } = string.Empty;

    [Advanced]
    [DisplayName("Container")]
    public string OverrideContainer { get; set; } = string.Empty;

    [Advanced]
    [DisplayName("Video codec")]
    public string OverrideVideoCodec { get; set; } = string.Empty;

    [Advanced]
    [DisplayName("Audio codec")]
    public string OverrideAudioCodec { get; set; } = string.Empty;

    [Advanced]
    public CaptionItem SafetyCaption { get; set; } = new CaptionItem("Schedule and safety");

    [Advanced]
    [DisplayName("Minimum minutes between automatic runs")]
    [MinValue(1)]
    public int MinimumIntervalMinutes { get; set; } = 15;

    [Advanced]
    [DisplayName("Dry run")]
    [Description("Plan and report this route without creating downloads.")]
    public bool RouteDryRun { get; set; }

    [Advanced]
    [DisplayName("Most downloads to create per run")]
    [MinValue(0)]
    public int MaximumCreates { get; set; } = 100;

    [Advanced]
    [DisplayName("Continue after an error")]
    public bool ContinueOnError { get; set; } = true;

    [Browsable(false)]
    public List<EditorSelectOption> DeviceOptions { get; set; } = new List<EditorSelectOption>();

    [Browsable(false)]
    public List<EditorSelectOption> UserFilterOptions { get; set; } = new List<EditorSelectOption>();

    [Browsable(false)]
    public List<EditorSelectOption> UserOverrideOptions { get; set; } = new List<EditorSelectOption>();

    // ManyToOne means the same as OneToMany and is not offered twice.
    [Browsable(false)]
    public List<EditorSelectOption> TopologyOptions { get; } = new List<EditorSelectOption>
    {
        new EditorSelectOption(nameof(SyncTopology.OneToMany), "One way"),
        new EditorSelectOption(nameof(SyncTopology.Bidirectional), "Both ways between two devices"),
        new EditorSelectOption(nameof(SyncTopology.Mesh), "Between all selected devices"),
        new EditorSelectOption(nameof(SyncTopology.Explicit), "Custom connections"),
    };

    [Browsable(false)]
    public List<EditorSelectOption> StatusOptions { get; } = Enum.GetNames(typeof(SyncJobStatus))
        .Select(status => new EditorSelectOption(status, status.SplitByCasing())).ToList();

    [Browsable(false)]
    public List<EditorSelectOption> CategoryOptions { get; } = new List<EditorSelectOption>
    {
        new EditorSelectOption(string.Empty, "Any download"),
        new EditorSelectOption(nameof(SyncCategory.Latest), "Latest"),
        new EditorSelectOption(nameof(SyncCategory.NextUp), "Next up"),
        new EditorSelectOption(nameof(SyncCategory.Resume), "Continue watching"),
    };
}

// Emby's web client ignores its own IsAdvanced attribute.
[AttributeUsage(AttributeTargets.Property)]
internal sealed class AdvancedAttribute : VisibleConditionAttribute
{
    public AdvancedAttribute() : base(nameof(DashboardPageOptions.ShowAdvanced), MediaBrowser.Model.Attributes.SimpleCondition.IsTrue)
    {
    }
}

internal enum DashboardCommand
{
    Refresh,
    PreviewAll,
    ApplyAll,
    NewRoute,
    SelectRoute,
    ToggleRoute,
    DeleteRoute,
    SaveRoute,
    PreviewRoute,
    ApplyRoute,
}
