using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using EmbyDownloadsSync.Core.Domain;

namespace EmbyDownloadsSync.Plugin.UI.Dashboard;

// The form shows "not set" as zero or empty text.
internal static class RouteForm
{
    public static void Fill(DashboardPageOptions form, SyncRoute route, DeviceDirectory devices)
    {
        form.RouteName = route.Name;
        form.RouteEnabled = route.Enabled;
        form.Topology = (route.Topology == SyncTopology.ManyToOne ? SyncTopology.OneToMany : route.Topology).ToString();
        form.SourceDeviceIds = string.Join(",", route.SourceDeviceIds);
        form.TargetDeviceIds = string.Join(",", route.TargetDeviceIds);
        form.ExplicitEdges = string.Join("\n", route.ExplicitEdges.Select(edge => $"{devices.GetNameOrId(edge.SourceDeviceId, '>')} > {devices.GetNameOrId(edge.TargetDeviceId, '>')}"));
        form.MatchMode = route.MatchMode;
        form.ConflictPolicy = route.ConflictPolicy;
        form.MinimumIntervalMinutes = route.MinimumIntervalMinutes;
        form.RecreateDeleted = route.RecreateDeleted;

        var filter = route.Filter;
        form.IncludeNamePattern = filter.IncludeNamePattern;
        form.ExcludeNamePattern = filter.ExcludeNamePattern;
        form.PatternsAreRegularExpressions = filter.PatternsAreRegularExpressions;
        form.IncludedStatuses = string.Join(",", filter.IncludedStatuses);
        form.ExcludedStatuses = string.Join(",", filter.ExcludedStatuses);
        form.UserIdFilter = Text(filter.UserId);
        form.CategoryFilter = filter.Category;
        form.UnwatchedOnlyFilter = filter.UnwatchedOnly;
        form.SyncNewContentFilter = filter.SyncNewContent;
        form.QualityFilter = filter.Quality;
        form.ProfileFilter = filter.Profile;
        form.ContainerFilter = filter.Container;
        form.VideoCodecFilter = filter.VideoCodec;
        form.AudioCodecFilter = filter.AudioCodec;
        form.MinimumBitrate = filter.MinimumBitrate ?? 0;
        form.MaximumBitrate = filter.MaximumBitrate ?? 0;
        form.MinimumItemLimit = filter.MinimumItemLimit ?? 0;
        form.MaximumItemLimit = filter.MaximumItemLimit ?? 0;
        form.IncludedItemIds = string.Join(", ", filter.IncludedItemIds);
        form.ExcludedItemIds = string.Join(", ", filter.ExcludedItemIds);
        form.MaximumAgeDays = filter.MaximumAgeDays ?? 0;

        var transform = route.Transform;
        form.OverrideUserId = transform.OverrideUserId ? Text(transform.UserId) : string.Empty;
        form.OverrideUnwatchedOnly = transform.UnwatchedOnly;
        form.OverrideSyncNewContent = transform.SyncNewContent;
        form.OverrideItemLimit = transform.ItemLimit ?? 0;
        form.OverrideQuality = transform.Quality;
        form.OverrideBitrate = transform.Bitrate ?? 0;
        form.OverrideProfile = transform.Profile;
        form.OverrideContainer = transform.Container;
        form.OverrideVideoCodec = transform.VideoCodec;
        form.OverrideAudioCodec = transform.AudioCodec;

        form.RouteDryRun = route.Safety.DryRun;
        form.MaximumCreates = route.Safety.MaximumCreates;
        form.ContinueOnError = route.Safety.ContinueOnError;
    }

    // Settings without a form field keep the value they have in the route.
    public static void Apply(DashboardPageOptions form, SyncRoute route, DeviceDirectory devices)
    {
        route.Name = Trim(form.RouteName);
        route.Enabled = form.RouteEnabled;
        route.Topology = (SyncTopology)Enum.Parse(typeof(SyncTopology), form.Topology);
        var isExplicit = route.Topology == SyncTopology.Explicit;
        route.SourceDeviceIds = isExplicit ? new List<string>() : Split(form.SourceDeviceIds);
        route.TargetDeviceIds = isExplicit ? new List<string>() : Split(form.TargetDeviceIds);
        route.ExplicitEdges = isExplicit ? ParseEdges(form.ExplicitEdges, devices) : new List<DeviceEdge>();
        route.MatchMode = form.MatchMode;
        route.ConflictPolicy = form.ConflictPolicy;
        route.MinimumIntervalMinutes = form.MinimumIntervalMinutes;
        route.RecreateDeleted = form.RecreateDeleted;

        route.Filter = new JobFilter
        {
            IncludeNamePattern = Trim(form.IncludeNamePattern),
            ExcludeNamePattern = Trim(form.ExcludeNamePattern),
            PatternsAreRegularExpressions = form.PatternsAreRegularExpressions,
            IncludedStatuses = Split(form.IncludedStatuses),
            ExcludedStatuses = Split(form.ExcludedStatuses),
            UserId = ParseUserId(form.UserIdFilter),
            Category = Trim(form.CategoryFilter),
            UnwatchedOnly = form.UnwatchedOnlyFilter,
            SyncNewContent = form.SyncNewContentFilter,
            Quality = Trim(form.QualityFilter),
            Profile = Trim(form.ProfileFilter),
            Container = Trim(form.ContainerFilter),
            VideoCodec = Trim(form.VideoCodecFilter),
            AudioCodec = Trim(form.AudioCodecFilter),
            MinimumBitrate = PositiveOrNull(form.MinimumBitrate),
            MaximumBitrate = PositiveOrNull(form.MaximumBitrate),
            MinimumItemLimit = PositiveOrNull(form.MinimumItemLimit),
            MaximumItemLimit = PositiveOrNull(form.MaximumItemLimit),
            IncludedItemIds = ParseItemIds(form.IncludedItemIds),
            ExcludedItemIds = ParseItemIds(form.ExcludedItemIds),
            MaximumAgeDays = PositiveOrNull(form.MaximumAgeDays),
        };

        var overrideUserId = ParseUserId(form.OverrideUserId);
        route.Transform = new JobTransform
        {
            UserId = overrideUserId,
            OverrideUserId = overrideUserId.HasValue,
            UnwatchedOnly = form.OverrideUnwatchedOnly,
            SyncNewContent = form.OverrideSyncNewContent,
            ItemLimit = PositiveOrNull(form.OverrideItemLimit),
            Quality = Trim(form.OverrideQuality),
            Bitrate = PositiveOrNull(form.OverrideBitrate),
            Profile = Trim(form.OverrideProfile),
            Container = Trim(form.OverrideContainer),
            VideoCodec = Trim(form.OverrideVideoCodec),
            AudioCodec = Trim(form.OverrideAudioCodec),
        };

        var hasSeparateMutationLimit = route.Safety.MaximumMutations != route.Safety.MaximumCreates;
        route.Safety.DryRun = form.RouteDryRun;
        route.Safety.MaximumCreates = form.MaximumCreates;
        if (!hasSeparateMutationLimit) route.Safety.MaximumMutations = form.MaximumCreates;
        route.Safety.ContinueOnError = form.ContinueOnError;
    }

    private static string Trim(string? value) => value?.Trim() ?? string.Empty;

    private static string Text(long? value) => value?.ToString(CultureInfo.InvariantCulture) ?? string.Empty;

    private static int? PositiveOrNull(int value) => value > 0 ? value : (int?)null;

    private static List<string> Split(string? value) => (value ?? string.Empty)
        .Split(',')
        .Select(part => part.Trim())
        .Where(part => part.Length > 0)
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToList();

    private static long? ParseUserId(string? value) =>
        string.IsNullOrWhiteSpace(value) ? (long?)null : ParseId(value!, "user");

    private static List<long> ParseItemIds(string? value) => Split(value).Select(part => ParseId(part, "item")).ToList();

    private static long ParseId(string value, string kind) =>
        long.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out var id)
            ? id
            : throw new FormatException($"'{value}' is not a valid {kind} ID.");

    private static List<DeviceEdge> ParseEdges(string? value, DeviceDirectory devices) => (value ?? string.Empty)
        .Split(new[] { '\r', '\n' }, StringSplitOptions.RemoveEmptyEntries)
        .Where(line => !string.IsNullOrWhiteSpace(line))
        .Select(line => line.Split('>'))
        .Select(devicePair => devicePair.Length == 2
            ? new DeviceEdge { SourceDeviceId = devices.ResolveId(devicePair[0]), TargetDeviceId = devices.ResolveId(devicePair[1]) }
            : throw new FormatException("Write one connection per line, for example Phone > Tablet."))
        .ToList();
}
