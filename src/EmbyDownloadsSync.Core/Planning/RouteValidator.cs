using System;
using System.Collections.Generic;
using System.Linq;
using EmbyDownloadsSync.Core.Domain;

namespace EmbyDownloadsSync.Core.Planning;

// Whether the devices exist is decided per run by the planner.
public sealed class RouteValidator
{
    private const int LargestAgeDays = 36_500;

    public IList<string> Validate(SyncRoute route)
    {
        if (route == null) throw new ArgumentNullException(nameof(route));
        if (HasMissingSection(route)) return new List<string> { "Route lists, filter, transform, and safety sections cannot be null." };

        var errors = new List<string>();
        if (string.IsNullOrWhiteSpace(route.Id)) errors.Add("Route ID is required.");
        if (string.IsNullOrWhiteSpace(route.Name)) errors.Add("Route name is required.");
        if (route.MinimumIntervalMinutes < 1) errors.Add("Minimum interval must be at least one minute.");
        if (route.Safety.MaximumCreates < 0 || route.Safety.MaximumDeletes < 0 || route.Safety.MaximumMutations < 0)
            errors.Add("Safety limits cannot be negative.");
        if (route.Transform.OverrideUserId && !(route.Transform.UserId > 0))
            errors.Add("Overriding the user requires a user ID.");
        ValidateFilter(route.Filter, errors);
        ValidateEdges(route, errors);
        return errors;
    }

    private static bool HasMissingSection(SyncRoute route) =>
        route.SourceDeviceIds == null || route.TargetDeviceIds == null ||
        route.ExplicitEdges == null || route.ExplicitEdges.Contains(null!) ||
        route.Transform == null || route.Safety == null || route.Filter == null ||
        route.Filter.IncludedStatuses == null || route.Filter.ExcludedStatuses == null ||
        route.Filter.IncludedItemIds == null || route.Filter.ExcludedItemIds == null;

    private static void ValidateFilter(JobFilter filter, ICollection<string> errors)
    {
        ValidatePattern(filter.IncludeNamePattern, filter.PatternsAreRegularExpressions, "include", errors);
        ValidatePattern(filter.ExcludeNamePattern, filter.PatternsAreRegularExpressions, "exclude", errors);
        if (filter.MinimumBitrate > filter.MaximumBitrate) errors.Add("Minimum bitrate cannot exceed maximum bitrate.");
        if (filter.MinimumItemLimit > filter.MaximumItemLimit) errors.Add("Minimum item limit cannot exceed maximum item limit.");
        if (filter.MaximumAgeDays < 1 || filter.MaximumAgeDays > LargestAgeDays)
            errors.Add($"Maximum job age must be between 1 and {LargestAgeDays} days.");
    }

    private static void ValidatePattern(string pattern, bool isRegularExpression, string label, ICollection<string> errors)
    {
        try { JobMatcher.CompileName(pattern, isRegularExpression); }
        catch (ArgumentException exception) { errors.Add($"The {label} regular expression is invalid: {exception.Message}"); }
    }

    private static void ValidateEdges(SyncRoute route, ICollection<string> errors)
    {
        IList<DeviceEdge> edges;
        try
        {
            edges = CompileEdges(route);
        }
        catch (InvalidOperationException exception)
        {
            errors.Add(exception.Message);
            return;
        }

        if (edges.Count == 0) errors.Add("Select at least one source and one target device.");
        if (edges.Any(edge => string.Equals(edge.SourceDeviceId, edge.TargetDeviceId, StringComparison.OrdinalIgnoreCase)))
            errors.Add("A device cannot synchronize to itself.");
    }

    public static IList<DeviceEdge> CompileEdges(SyncRoute route)
    {
        var sources = Clean(route.SourceDeviceIds);
        var targets = Clean(route.TargetDeviceIds);
        var result = new List<DeviceEdge>();
        switch (route.Topology)
        {
            case SyncTopology.OneToMany:
            case SyncTopology.ManyToOne:
                result.AddRange(sources.SelectMany(source => targets.Select(target => Edge(source, target))));
                break;
            case SyncTopology.Bidirectional:
                var pair = sources.Concat(targets).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                if (pair.Count != 2) throw new InvalidOperationException("Bidirectional routes require exactly two distinct devices.");
                result.Add(Edge(pair[0], pair[1]));
                result.Add(Edge(pair[1], pair[0]));
                break;
            case SyncTopology.Mesh:
                var devices = sources.Concat(targets).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
                if (devices.Count < 2) throw new InvalidOperationException("Mesh routes require at least two devices.");
                foreach (var source in devices)
                    foreach (var target in devices)
                        if (!string.Equals(source, target, StringComparison.OrdinalIgnoreCase)) result.Add(Edge(source, target));
                break;
            case SyncTopology.Explicit:
                result.AddRange(route.ExplicitEdges.Select(edge => Edge(edge.SourceDeviceId, edge.TargetDeviceId)));
                break;
            default:
                throw new InvalidOperationException($"Topology '{route.Topology}' is not supported.");
        }

        return result
            .Where(edge => !string.IsNullOrWhiteSpace(edge.SourceDeviceId) && !string.IsNullOrWhiteSpace(edge.TargetDeviceId))
            .GroupBy(edge => edge.SourceDeviceId + "\u001f" + edge.TargetDeviceId, StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .ToList();
    }

    private static List<string> Clean(IEnumerable<string> values) => values
        .Where(value => !string.IsNullOrWhiteSpace(value))
        .Select(value => value.Trim())
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .ToList();

    private static DeviceEdge Edge(string source, string target) => new DeviceEdge
    {
        SourceDeviceId = source?.Trim() ?? string.Empty,
        TargetDeviceId = target?.Trim() ?? string.Empty,
    };
}
