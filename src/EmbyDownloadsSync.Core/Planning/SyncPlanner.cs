using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using EmbyDownloadsSync.Core.Domain;

namespace EmbyDownloadsSync.Core.Planning;

public sealed class SyncPlanner
{
    private readonly RouteValidator validator = new RouteValidator();

    // Dry-run routes come last: their jobs are never created, so they must not displace the same job in a live
    // route.
    public SyncPlan Build(PlanningSnapshot snapshot, IEnumerable<SyncRoute> routes)
    {
        if (snapshot == null) throw new ArgumentNullException(nameof(snapshot));
        if (routes == null) throw new ArgumentNullException(nameof(routes));

        var run = new PlanningRun(snapshot);
        foreach (var route in routes.OrderBy(route => route.Safety?.DryRun == true))
        {
            var errors = validator.Validate(route);
            if (errors.Count == 0) run.PlanRoute(route);
            else foreach (var error in errors) run.Warn(route, error);
        }

        return run.Plan;
    }

    private sealed class PlanningRun
    {
        private readonly PlanningSnapshot snapshot;
        private readonly HashSet<string> knownDevices;
        private readonly ILookup<string, DownloadJob> jobsByDevice;
        private readonly ILookup<string, ManagedJob> managedJobsByDevice;
        private readonly HashSet<long?> managedJobIds;
        private readonly Dictionary<string, PlanTarget> targets = new Dictionary<string, PlanTarget>(StringComparer.OrdinalIgnoreCase);

        public PlanningRun(PlanningSnapshot snapshot)
        {
            this.snapshot = snapshot;
            Plan = new SyncPlan { CreatedUtc = snapshot.CapturedUtc };
            knownDevices = new HashSet<string>(snapshot.KnownDeviceIds, StringComparer.OrdinalIgnoreCase);
            jobsByDevice = snapshot.Jobs.ToLookup(job => job.TargetId, StringComparer.OrdinalIgnoreCase);
            managedJobIds = new HashSet<long?>(snapshot.ManagedJobs.Select(job => (long?)job.JobId));
            managedJobsByDevice = snapshot.ManagedJobs.ToLookup(job => job.TargetDeviceId, StringComparer.OrdinalIgnoreCase);
        }

        public SyncPlan Plan { get; }

        public void Warn(SyncRoute route, string message) => Plan.Warnings.Add($"{route.Name}: {message}");

        public void PlanRoute(SyncRoute route)
        {
            if (route.ReconciliationMode == ReconciliationMode.ManagedExact)
                Warn(route, "managed cleanup is not available yet, so this route only creates downloads.");

            IList<Candidate> candidates;
            try
            {
                candidates = CollectCandidates(route, KnownEdges(route));
            }
            catch (RegexMatchTimeoutException)
            {
                Warn(route, "a name pattern took too long to evaluate, so the route was skipped.");
                return;
            }

            var createsLeft = Math.Min(route.Safety.MaximumCreates, route.Safety.MaximumMutations);
            foreach (var candidate in ResolveSources(route, candidates))
            {
                var action = Evaluate(route, candidate);
                if (action.Type == PlanActionType.Create)
                {
                    if (createsLeft > 0)
                    {
                        createsLeft--;
                        Target(candidate).AddPlanned(candidate.Desired, AllowsVariants(route));
                    }
                    else
                    {
                        action.Type = PlanActionType.LimitExceeded;
                        action.Reason = "The route reached its creation limit.";
                    }
                }

                Plan.Actions.Add(action);
            }
        }

        private List<DeviceEdge> KnownEdges(SyncRoute route)
        {
            var edges = RouteValidator.CompileEdges(route);
            var unknownDevices = edges
                .SelectMany(edge => new[] { edge.SourceDeviceId, edge.TargetDeviceId })
                .Where(deviceId => !knownDevices.Contains(deviceId))
                .Distinct(StringComparer.OrdinalIgnoreCase);
            foreach (var deviceId in unknownDevices)
                Warn(route, $"device '{deviceId}' was not found, so its connections were skipped.");
            return edges.Where(edge => knownDevices.Contains(edge.SourceDeviceId) && knownDevices.Contains(edge.TargetDeviceId)).ToList();
        }

        private List<Candidate> CollectCandidates(SyncRoute route, IEnumerable<DeviceEdge> edges)
        {
            var matcher = new JobMatcher(route.Filter, snapshot.CapturedUtc);
            var candidates = new List<Candidate>();
            var skipped = new List<PlanAction>();
            foreach (var edge in edges)
            {
                foreach (var source in jobsByDevice[edge.SourceDeviceId])
                {
                    var candidate = new Candidate(edge, source, JobTransformer.Apply(source, edge.TargetDeviceId, route.Transform));
                    if (candidate.ContentKey.Length == 0)
                        skipped.Add(CreateAction(PlanActionType.SkipFiltered, route, candidate, "The job requests no items or category, so it cannot be copied."));
                    else if (!matcher.Matches(source))
                        skipped.Add(CreateAction(PlanActionType.SkipFiltered, route, candidate, "The job was excluded by the route filter."));
                    else
                        candidates.Add(candidate);
                }
            }

            foreach (var action in skipped) Plan.Actions.Add(action);
            return candidates;
        }

        private IEnumerable<Candidate> ResolveSources(SyncRoute route, IEnumerable<Candidate> candidates)
        {
            var contentGroups = candidates.GroupBy(
                candidate => (Device: candidate.Edge.TargetDeviceId.ToUpperInvariant(), candidate.ContentKey));
            foreach (var group in contentGroups)
            {
                var variants = new List<Candidate>();
                foreach (var sameRequest in group.GroupBy(candidate => JobIdentity.Key(candidate.Desired, JobMatchMode.Exact)))
                {
                    var lastRequestedUtc = LastRequestedUtc(sameRequest);
                    foreach (var candidate in sameRequest) candidate.LastRequestedUtc = lastRequestedUtc;
                    variants.Add(sameRequest.First());
                }

                if (variants.Count > 1 && route.ConflictPolicy == ConflictPolicy.ReportOnly)
                {
                    foreach (var variant in variants)
                        Plan.Actions.Add(CreateAction(PlanActionType.Conflict, route, variant, "Sources request this content with different settings."));
                    continue;
                }

                var selected = AllowsVariants(route) ? variants : new List<Candidate> { SelectSource(route, group.ToList()) };
                foreach (var candidate in group.Except(selected))
                    Plan.Actions.Add(CreateAction(PlanActionType.SkipSuperseded, route, candidate, "Another source supplies this content."));
                foreach (var candidate in selected) yield return candidate;
            }
        }

        // Jobs that this plugin created are not requests.
        private DateTime? LastRequestedUtc(IEnumerable<Candidate> sameRequest) =>
            sameRequest.Where(candidate => !managedJobIds.Contains(candidate.Source.Id)).Max(candidate => candidate.Source.DateCreatedUtc);

        private Candidate SelectSource(SyncRoute route, IReadOnlyList<Candidate> candidates)
        {
            switch (route.ConflictPolicy)
            {
                case ConflictPolicy.KeepTarget:
                    return candidates.FirstOrDefault(candidate => Target(candidate).Existing.Find(candidate.Desired, route.MatchMode) != null) ?? candidates[0];
                case ConflictPolicy.PreferNewestSource:
                    return candidates.OrderByDescending(candidate => candidate.Source.DateCreatedUtc ?? DateTime.MinValue).First();
                case ConflictPolicy.PreferHigherBitrate:
                    return candidates.OrderByDescending(candidate => candidate.Desired.GetEffectiveBitrate() ?? 0).First();
                case ConflictPolicy.PreferLowerBitrate:
                    return candidates.OrderBy(candidate => candidate.Desired.GetEffectiveBitrate() ?? int.MaxValue).First();
                default:
                    return candidates[0];
            }
        }

        private PlanAction Evaluate(SyncRoute route, Candidate candidate)
        {
            var target = Target(candidate);
            var existing = target.Existing.Find(candidate.Desired, route.MatchMode);
            if (existing != null)
                return CreateAction(PlanActionType.SkipExisting, route, candidate, "An equivalent target job already exists.", existing.Id);

            var managedJobId = target.FindManagedJobId(candidate.Desired);
            if (managedJobId.HasValue)
                return CreateAction(PlanActionType.SkipExisting, route, candidate, "An earlier run already created this job.", managedJobId);

            var sameContent = target.Existing.Find(candidate.Desired, JobMatchMode.ContentOnly);
            if (sameContent != null && !AllowsVariants(route))
            {
                var type = route.ReconciliationMode == ReconciliationMode.ReportDrift ? PlanActionType.Drift : PlanActionType.Conflict;
                return CreateAction(type, route, candidate, "The target already has this content with different settings, which were preserved.", sameContent.Id);
            }

            if (!route.RecreateDeleted && target.WasDeleted(candidate.Desired, candidate.LastRequestedUtc))
                return CreateAction(PlanActionType.SkipDeleted, route, candidate, "This copy was deleted from the target.");
            if (target.HasPlannedMatch(candidate.Desired, route.MatchMode))
                return CreateAction(PlanActionType.SkipSuperseded, route, candidate, "An earlier route already planned the same target job.");
            if (target.ConflictsWithPlanned(candidate.Desired, AllowsVariants(route)))
                return CreateAction(PlanActionType.Conflict, route, candidate, "An earlier route planned this content with different settings.");

            return CreateAction(PlanActionType.Create, route, candidate, sameContent == null
                ? "The target is missing this job."
                : "The target has this content with different settings; the route adds a variant.");
        }

        private PlanTarget Target(Candidate candidate)
        {
            var deviceId = candidate.Edge.TargetDeviceId;
            if (!targets.TryGetValue(deviceId, out var target))
                targets.Add(deviceId, target = new PlanTarget(jobsByDevice[deviceId].ToList(), managedJobsByDevice[deviceId]));
            return target;
        }

        private static bool AllowsVariants(SyncRoute route) => route.ConflictPolicy == ConflictPolicy.CreateVariant;

        private static PlanAction CreateAction(PlanActionType type, SyncRoute route, Candidate candidate, string reason, long? existingJobId = null) =>
            new PlanAction
            {
                Type = type,
                RouteId = route.Id,
                RouteName = route.Name,
                SourceDeviceId = candidate.Edge.SourceDeviceId,
                TargetDeviceId = candidate.Edge.TargetDeviceId,
                Job = candidate.Desired,
                ExistingJobId = existingJobId,
                Reason = reason,
            };
    }

    private sealed class Candidate
    {
        public Candidate(DeviceEdge edge, DownloadJob source, DownloadJob desired)
        {
            Edge = edge;
            Source = source;
            Desired = desired;
            ContentKey = JobIdentity.Key(desired, JobMatchMode.ContentOnly);
        }

        public DeviceEdge Edge { get; }

        public DownloadJob Source { get; }

        public DownloadJob Desired { get; }

        public string ContentKey { get; }

        public DateTime? LastRequestedUtc { get; set; }
    }
}
