using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using EmbyDownloadsSync.Core.Domain;

namespace EmbyDownloadsSync.Core.Planning;

internal sealed class JobMatcher
{
    private static readonly TimeSpan PatternTimeout = TimeSpan.FromMilliseconds(500);

    private readonly JobFilter filter;
    private readonly Regex? includeName;
    private readonly Regex? excludeName;
    private readonly HashSet<string> includedStatuses;
    private readonly HashSet<string> excludedStatuses;
    private readonly HashSet<long> includedItemIds;
    private readonly HashSet<long> excludedItemIds;
    private readonly DateTime? oldestCreationUtc;

    public JobMatcher(JobFilter filter, DateTime snapshotUtc)
    {
        this.filter = filter;
        includeName = CompileName(filter.IncludeNamePattern, filter.PatternsAreRegularExpressions);
        excludeName = CompileName(filter.ExcludeNamePattern, filter.PatternsAreRegularExpressions);
        includedStatuses = new HashSet<string>(filter.IncludedStatuses, StringComparer.OrdinalIgnoreCase);
        excludedStatuses = new HashSet<string>(filter.ExcludedStatuses, StringComparer.OrdinalIgnoreCase);
        includedItemIds = new HashSet<long>(filter.IncludedItemIds);
        excludedItemIds = new HashSet<long>(filter.ExcludedItemIds);
        oldestCreationUtc = filter.MaximumAgeDays.HasValue ? snapshotUtc.AddDays(-filter.MaximumAgeDays.Value) : (DateTime?)null;
    }

    public static Regex? CompileName(string pattern, bool isRegularExpression)
    {
        if (string.IsNullOrWhiteSpace(pattern)) return null;
        var expression = isRegularExpression
            ? pattern
            : "^" + Regex.Escape(pattern).Replace("\\*", ".*").Replace("\\?", ".") + "$";
        return new Regex(expression, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant, PatternTimeout);
    }

    public bool Matches(DownloadJob job) =>
        MatchesStatus(job.Status) &&
        MatchesSettings(job) &&
        InRange(job.GetEffectiveBitrate(), filter.MinimumBitrate, filter.MaximumBitrate) &&
        InRange(job.ItemLimit, filter.MinimumItemLimit, filter.MaximumItemLimit) &&
        (!oldestCreationUtc.HasValue || job.DateCreatedUtc >= oldestCreationUtc) &&
        (includedItemIds.Count == 0 || job.RequestedItemIds.Any(includedItemIds.Contains)) &&
        !job.RequestedItemIds.Any(excludedItemIds.Contains) &&
        includeName?.IsMatch(job.Name) != false &&
        excludeName?.IsMatch(job.Name) != true;

    private bool MatchesStatus(string status) =>
        (includedStatuses.Count == 0 || includedStatuses.Contains(status)) && !excludedStatuses.Contains(status);

    private bool MatchesSettings(DownloadJob job) =>
        (!filter.UserId.HasValue || filter.UserId == job.UserId) &&
        (!filter.UnwatchedOnly.HasValue || filter.UnwatchedOnly == job.UnwatchedOnly) &&
        (!filter.SyncNewContent.HasValue || filter.SyncNewContent == job.SyncNewContent) &&
        EqualsOrEmpty(filter.Category, job.Category) &&
        EqualsOrEmpty(filter.Quality, job.Quality) &&
        EqualsOrEmpty(filter.Profile, job.Profile) &&
        EqualsOrEmpty(filter.Container, job.Container) &&
        EqualsOrEmpty(filter.VideoCodec, job.VideoCodec) &&
        EqualsOrEmpty(filter.AudioCodec, job.AudioCodec);

    private static bool InRange(int? value, int? minimum, int? maximum) =>
        (!minimum.HasValue || value >= minimum) && (!maximum.HasValue || value <= maximum);

    private static bool EqualsOrEmpty(string filter, string value) =>
        string.IsNullOrWhiteSpace(filter) || string.Equals(filter.Trim(), value.Trim(), StringComparison.OrdinalIgnoreCase);
}
