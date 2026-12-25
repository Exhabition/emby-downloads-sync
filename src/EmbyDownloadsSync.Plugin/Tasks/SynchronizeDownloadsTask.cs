using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MediaBrowser.Model.Tasks;

namespace EmbyDownloadsSync.Plugin.Tasks;

public sealed class SynchronizeDownloadsTask : IScheduledTask
{
    public string Name => "Synchronize download jobs";

    public string Key => "EmbyDownloadsSync";

    public string Description => "Evaluates enabled synchronization routes and creates missing Emby download jobs.";

    public string Category => "Emby Downloads Sync";

    public Task Execute(CancellationToken cancellationToken, IProgress<double> progress) =>
        Plugin.Instance.Runtime.Synchronizer.RunScheduledAsync(progress, cancellationToken);

    public IEnumerable<TaskTriggerInfo> GetDefaultTriggers() => new[]
    {
        new TaskTriggerInfo { Type = "IntervalTrigger", IntervalTicks = TimeSpan.FromMinutes(15).Ticks },
    };
}
