using System;
using System.Collections.Generic;
using System.Linq;

namespace EmbyDownloadsSync.Core.Domain;

public enum PlanActionType
{
    Create,

    SkipExisting,

    SkipFiltered,

    Conflict,

    Drift,

    // Reserved for managed cleanup, which does not exist yet.
    DeleteManaged,

    LimitExceeded,

    SkipSuperseded,

    SkipDeleted,
}

public sealed class PlanningSnapshot
{
    public IList<DownloadJob> Jobs { get; set; } = new List<DownloadJob>();

    public IList<string> KnownDeviceIds { get; set; } = new List<string>();

    // Includes jobs that were deleted since.
    public IList<ManagedJob> ManagedJobs { get; set; } = new List<ManagedJob>();

    public DateTime CapturedUtc { get; set; } = DateTime.UtcNow;
}

public sealed class ManagedJob
{
    public string TargetDeviceId { get; set; } = string.Empty;

    public long JobId { get; set; }

    // Identifies the requested job. Emby may have stored it with other settings.
    public string Fingerprint { get; set; } = string.Empty;

    public DateTime LastSeenUtc { get; set; }
}

public sealed class PlanAction
{
    public PlanActionType Type { get; set; }

    public string RouteId { get; set; } = string.Empty;

    public string RouteName { get; set; } = string.Empty;

    public string SourceDeviceId { get; set; } = string.Empty;

    public string TargetDeviceId { get; set; } = string.Empty;

    public DownloadJob? Job { get; set; }

    public long? ExistingJobId { get; set; }

    public long? CreatedJobId { get; set; }

    public string Reason { get; set; } = string.Empty;

    public bool IsSkipped() =>
        Type == PlanActionType.SkipExisting ||
        Type == PlanActionType.SkipFiltered ||
        Type == PlanActionType.SkipSuperseded ||
        Type == PlanActionType.SkipDeleted;
}

public sealed class SyncPlan
{
    public DateTime CreatedUtc { get; set; } = DateTime.UtcNow;

    public IList<PlanAction> Actions { get; set; } = new List<PlanAction>();

    public IList<string> Warnings { get; set; } = new List<string>();

    public int CreateCount => Count(PlanActionType.Create);

    public int ConflictCount => Count(PlanActionType.Conflict) + Count(PlanActionType.Drift);

    public int LimitedCount => Count(PlanActionType.LimitExceeded);

    public int SkippedCount => Actions.Count(action => action.IsSkipped());

    private int Count(PlanActionType type) => Actions.Count(action => action.Type == type);
}
