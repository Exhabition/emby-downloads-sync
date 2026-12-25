using EmbyDownloadsSync.Core.Domain;
using EmbyDownloadsSync.Core.Planning;

namespace EmbyDownloadsSync.Tests;

public sealed class JobIdentityTests
{
    [Fact]
    public void ContentIdentityIgnoresItemOrderAndDuplicates()
    {
        var first = Job("one", 30, 10, 20, 20);
        var second = Job("two", 20, 30, 10);

        Assert.Equal(JobIdentity.Key(first, JobMatchMode.ContentOnly), JobIdentity.Key(second, JobMatchMode.ContentOnly));
    }

    [Fact]
    public void ExactIdentityDetectsTechnicalDifferences()
    {
        var first = Job("Movie", 10);
        first.Bitrate = 1_000_000;
        var second = Job("Movie", 10);
        second.Bitrate = 2_000_000;

        Assert.NotEqual(JobIdentity.Fingerprint(first, JobMatchMode.Exact), JobIdentity.Fingerprint(second, JobMatchMode.Exact));
        Assert.Equal(JobIdentity.Fingerprint(first, JobMatchMode.ContentOnly), JobIdentity.Fingerprint(second, JobMatchMode.ContentOnly));
    }

    [Fact]
    public void ExactIdentityIgnoresTheNameBecauseEmbyAssignsIt()
    {
        var first = Job("Old title", 10);
        var second = Job("New title", 10);

        Assert.Equal(JobIdentity.Key(first, JobMatchMode.Exact), JobIdentity.Key(second, JobMatchMode.Exact));
        Assert.NotEqual(JobIdentity.Key(first, JobMatchMode.NameAndContent), JobIdentity.Key(second, JobMatchMode.NameAndContent));
    }

    [Fact]
    public void AutomaticSelectionsAreIdentifiedByCategoryAndParent()
    {
        var latestMovies = new DownloadJob { Category = "Latest", ParentId = 3 };
        var latestSeries = new DownloadJob { Category = "Latest", ParentId = 5 };
        var nextUp = new DownloadJob { Category = "NextUp", ParentId = 5 };

        var keys = new[] { latestMovies, latestSeries, nextUp }.Select(job => JobIdentity.Key(job, JobMatchMode.ContentOnly));

        Assert.Equal(3, keys.Distinct().Count());
        Assert.Empty(JobIdentity.Key(new DownloadJob(), JobMatchMode.ContentOnly));
    }

    private static DownloadJob Job(string name, params long[] itemIds) => new DownloadJob
    {
        Name = name,
        RequestedItemIds = itemIds,
    };
}
