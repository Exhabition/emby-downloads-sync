using System;
using System.Collections.Generic;
using System.Linq;
using EmbyDownloadsSync.Core.Domain;

namespace EmbyDownloadsSync.Core.Planning;

internal sealed class PlanTarget
{
    private readonly JobIndex planned = new JobIndex();
    private readonly HashSet<string> contentWithoutVariants = new HashSet<string>(StringComparer.Ordinal);
    private readonly Dictionary<string, long> managedJobIds = new Dictionary<string, long>(StringComparer.Ordinal);
    private readonly ILookup<string, DateTime> deletedJobs;

    public PlanTarget(IReadOnlyCollection<DownloadJob> jobs, IEnumerable<ManagedJob> managedJobs)
    {
        Existing = new JobIndex(jobs);
        var jobIds = new HashSet<long>(jobs.Where(job => job.Id.HasValue).Select(job => job.Id!.Value));
        var managedByExistence = managedJobs.ToLookup(managed => jobIds.Contains(managed.JobId));
        foreach (var managed in managedByExistence[true]) managedJobIds[managed.Fingerprint] = managed.JobId;
        deletedJobs = managedByExistence[false].ToLookup(managed => managed.Fingerprint, managed => managed.LastSeenUtc, StringComparer.Ordinal);
    }

    public JobIndex Existing { get; }

    // Emby may have stored the job with adjusted settings, so comparing the jobs themselves is not enough.
    public long? FindManagedJobId(DownloadJob desired) =>
        managedJobIds.Count > 0 && managedJobIds.TryGetValue(JobIdentity.Fingerprint(desired, JobMatchMode.Exact), out var jobId)
            ? jobId
            : (long?)null;

    public bool WasDeleted(DownloadJob desired, DateTime? lastRequestedUtc) =>
        deletedJobs.Count > 0 &&
        deletedJobs[JobIdentity.Fingerprint(desired, JobMatchMode.Exact)].Any(lastSeenUtc => !(lastRequestedUtc > lastSeenUtc));

    public bool HasPlannedMatch(DownloadJob desired, JobMatchMode mode) => planned.Find(desired, mode) != null;

    // Variants may only stand beside each other when every route involved asks for them.
    public bool ConflictsWithPlanned(DownloadJob desired, bool allowsVariants) =>
        planned.Find(desired, JobMatchMode.ContentOnly) != null &&
        (!allowsVariants || contentWithoutVariants.Contains(JobIdentity.Key(desired, JobMatchMode.ContentOnly)));

    public void AddPlanned(DownloadJob job, bool allowsVariants)
    {
        planned.Add(job);
        if (!allowsVariants) contentWithoutVariants.Add(JobIdentity.Key(job, JobMatchMode.ContentOnly));
    }
}
