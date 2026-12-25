using System;
using System.Collections.Generic;
using System.ComponentModel;

namespace EmbyDownloadsSync.Core.Domain;

// OneToMany and ManyToOne both connect every source to every target.
public enum SyncTopology
{
    [Description("One device to other devices")]
    OneToMany,
    [Description("Several devices to one device")]
    ManyToOne,
    [Description("Both directions between two devices")]
    Bidirectional,
    [Description("Keep every device in sync")]
    Mesh,
    [Description("Custom connections")]
    Explicit,
}

public enum JobMatchMode
{
    [Description("Same content")]
    ContentOnly,
    [Description("Same content and user")]
    ContentAndUser,
    [Description("Same content and name")]
    NameAndContent,
    [Description("Same content, user, and download settings")]
    Exact,
}

// Existing target jobs are never changed; only CreateVariant adds a job beside them.
public enum ConflictPolicy
{
    [Description("Keep the target's download; otherwise use the first source")]
    KeepTarget,
    [Description("Use the first source")]
    PreferFirstSource,
    [Description("Use the most recently created source download")]
    PreferNewestSource,
    [Description("Use the source download with the highest bitrate")]
    PreferHigherBitrate,
    [Description("Use the source download with the lowest bitrate")]
    PreferLowerBitrate,
    [Description("Create a download for every variant")]
    CreateVariant,
    [Description("Report only, create nothing for conflicting content")]
    ReportOnly,
}

public enum ReconciliationMode
{
    [Description("Create missing downloads")]
    CreateOnly,
    [Description("Create missing downloads and report settings that differ")]
    ReportDrift,
    [Description("Managed cleanup (not available yet; behaves as create-only)")]
    ManagedExact,
}

public sealed class DeviceEdge
{
    public string SourceDeviceId { get; set; } = string.Empty;

    public string TargetDeviceId { get; set; } = string.Empty;
}

public sealed class JobFilter
{
    public string IncludeNamePattern { get; set; } = string.Empty;

    public string ExcludeNamePattern { get; set; } = string.Empty;

    public bool PatternsAreRegularExpressions { get; set; }

    public IList<string> IncludedStatuses { get; set; } = new List<string>();

    public IList<string> ExcludedStatuses { get; set; } = new List<string> { "Failed" };

    public IList<long> IncludedItemIds { get; set; } = new List<long>();

    public IList<long> ExcludedItemIds { get; set; } = new List<long>();

    public long? UserId { get; set; }

    public string Category { get; set; } = string.Empty;

    public bool? UnwatchedOnly { get; set; }

    public bool? SyncNewContent { get; set; }

    public string Quality { get; set; } = string.Empty;

    public string Profile { get; set; } = string.Empty;

    public string Container { get; set; } = string.Empty;

    public string VideoCodec { get; set; } = string.Empty;

    public string AudioCodec { get; set; } = string.Empty;

    public int? MinimumBitrate { get; set; }

    public int? MaximumBitrate { get; set; }

    public int? MinimumItemLimit { get; set; }

    public int? MaximumItemLimit { get; set; }

    public int? MaximumAgeDays { get; set; }
}

// Emby derives the job name from the requested media, so names cannot be overridden.
public sealed class JobTransform
{
    public long? UserId { get; set; }

    public bool OverrideUserId { get; set; }

    public bool? UnwatchedOnly { get; set; }

    public bool? SyncNewContent { get; set; }

    public int? ItemLimit { get; set; }

    public int? Bitrate { get; set; }

    public string Quality { get; set; } = string.Empty;

    public string Profile { get; set; } = string.Empty;

    public string Container { get; set; } = string.Empty;

    public string VideoCodec { get; set; } = string.Empty;

    public string AudioCodec { get; set; } = string.Empty;
}

public sealed class RouteSafety
{
    public bool DryRun { get; set; }

    public int MaximumCreates { get; set; } = 100;

    public int MaximumDeletes { get; set; }

    public int MaximumMutations { get; set; } = 100;

    public bool ContinueOnError { get; set; } = true;
}

public sealed class SyncRoute
{
    public string Id { get; set; } = Guid.NewGuid().ToString("N");

    public string Name { get; set; } = "New route";

    public bool Enabled { get; set; } = true;

    public SyncTopology Topology { get; set; } = SyncTopology.OneToMany;

    public IList<string> SourceDeviceIds { get; set; } = new List<string>();

    public IList<string> TargetDeviceIds { get; set; } = new List<string>();

    public IList<DeviceEdge> ExplicitEdges { get; set; } = new List<DeviceEdge>();

    public JobMatchMode MatchMode { get; set; } = JobMatchMode.Exact;

    public ConflictPolicy ConflictPolicy { get; set; } = ConflictPolicy.KeepTarget;

    public ReconciliationMode ReconciliationMode { get; set; } = ReconciliationMode.CreateOnly;

    public JobFilter Filter { get; set; } = new JobFilter();

    public JobTransform Transform { get; set; } = new JobTransform();

    public RouteSafety Safety { get; set; } = new RouteSafety();

    public int MinimumIntervalMinutes { get; set; } = 15;

    public bool RecreateDeleted { get; set; } = true;
}
