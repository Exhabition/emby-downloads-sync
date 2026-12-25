using System;
using System.Collections.Generic;
using EmbyDownloadsSync.Core.Domain;

namespace EmbyDownloadsSync.Core.Planning;

internal sealed class JobIndex
{
    private readonly List<DownloadJob> jobs = new List<DownloadJob>();
    private readonly Dictionary<JobMatchMode, Dictionary<string, DownloadJob>> jobsByMode =
        new Dictionary<JobMatchMode, Dictionary<string, DownloadJob>>();

    public JobIndex()
    {
    }

    public JobIndex(IEnumerable<DownloadJob> jobs) => this.jobs.AddRange(jobs);

    public void Add(DownloadJob job)
    {
        jobs.Add(job);
        foreach (var mode in jobsByMode) AddFirst(mode.Value, job, mode.Key);
    }

    public DownloadJob? Find(DownloadJob job, JobMatchMode mode)
    {
        if (!jobsByMode.TryGetValue(mode, out var jobsByKey))
        {
            jobsByKey = new Dictionary<string, DownloadJob>(StringComparer.Ordinal);
            foreach (var indexed in jobs) AddFirst(jobsByKey, indexed, mode);
            jobsByMode.Add(mode, jobsByKey);
        }

        return jobsByKey.TryGetValue(JobIdentity.Key(job, mode), out var match) ? match : null;
    }

    private static void AddFirst(IDictionary<string, DownloadJob> jobsByKey, DownloadJob job, JobMatchMode mode)
    {
        var key = JobIdentity.Key(job, mode);
        if (!jobsByKey.ContainsKey(key)) jobsByKey.Add(key, job);
    }
}
