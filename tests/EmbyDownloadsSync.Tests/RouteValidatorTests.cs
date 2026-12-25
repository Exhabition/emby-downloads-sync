using EmbyDownloadsSync.Core.Domain;
using EmbyDownloadsSync.Core.Planning;

namespace EmbyDownloadsSync.Tests;

public sealed class RouteValidatorTests
{
    [Fact]
    public void OneToManyCompilesOneEdgePerTarget()
    {
        var route = Route(SyncTopology.OneToMany, ["phone"], ["tablet", "laptop"]);

        var edges = RouteValidator.CompileEdges(route);

        Assert.Collection(edges,
            edge => Assert.Equal(("phone", "tablet"), (edge.SourceDeviceId, edge.TargetDeviceId)),
            edge => Assert.Equal(("phone", "laptop"), (edge.SourceDeviceId, edge.TargetDeviceId)));
    }

    [Fact]
    public void BidirectionalCompilesBothDirections()
    {
        var edges = RouteValidator.CompileEdges(Route(SyncTopology.Bidirectional, ["phone"], ["tablet"]));

        Assert.Equal(2, edges.Count);
        Assert.Contains(edges, edge => edge.SourceDeviceId == "phone" && edge.TargetDeviceId == "tablet");
        Assert.Contains(edges, edge => edge.SourceDeviceId == "tablet" && edge.TargetDeviceId == "phone");
    }

    [Fact]
    public void MeshCompilesEveryDirectedPair()
    {
        var edges = RouteValidator.CompileEdges(Route(SyncTopology.Mesh, ["one", "two", "three"], []));

        Assert.Equal(6, edges.Count);
        Assert.DoesNotContain(edges, edge => edge.SourceDeviceId == edge.TargetDeviceId);
    }

    [Fact]
    public void DirectedRoutesConnectEverySourceToEveryTarget()
    {
        var edges = RouteValidator.CompileEdges(Route(SyncTopology.OneToMany, ["phone", "laptop"], ["tablet", "tv"]));

        Assert.Equal(4, edges.Count);
        Assert.Contains(edges, edge => edge.SourceDeviceId == "laptop" && edge.TargetDeviceId == "tv");
    }

    [Fact]
    public void ValidationRejectsADeviceThatTargetsItself()
    {
        var errors = new RouteValidator().Validate(Route(SyncTopology.OneToMany, ["phone"], ["tablet", "PHONE"]));

        Assert.Contains("itself", Assert.Single(errors));
    }

    [Fact]
    public void ValidationRejectsARouteWithoutDevices()
    {
        Assert.Contains("at least one source", Assert.Single(new RouteValidator().Validate(Route(SyncTopology.OneToMany, [], []))));
    }

    [Fact]
    public void ValidationReportsMissingSectionsInsteadOfThrowing()
    {
        var withoutSources = Route(SyncTopology.OneToMany, ["phone"], ["tablet"]);
        withoutSources.SourceDeviceIds = null!;
        var withoutFilter = Route(SyncTopology.OneToMany, ["phone"], ["tablet"]);
        withoutFilter.Filter = null!;

        Assert.Single(new RouteValidator().Validate(withoutSources));
        Assert.Single(new RouteValidator().Validate(withoutFilter));
    }

    public static TheoryData<Action<SyncRoute>, string> InvalidSettings => new()
    {
        { route => route.Filter.MaximumAgeDays = int.MaxValue, "job age" },
        { route => route.Filter.MaximumAgeDays = -1, "job age" },
        { route => { route.Filter.MinimumBitrate = 2; route.Filter.MaximumBitrate = 1; }, "bitrate" },
        { route => { route.Filter.MinimumItemLimit = 2; route.Filter.MaximumItemLimit = 1; }, "item limit" },
        { route => { route.Filter.PatternsAreRegularExpressions = true; route.Filter.ExcludeNamePattern = "["; }, "regular expression" },
        { route => route.Transform.OverrideUserId = true, "user ID" },
        { route => route.Safety.MaximumCreates = -1, "negative" },
        { route => route.MinimumIntervalMinutes = 0, "interval" },
    };

    [Theory]
    [MemberData(nameof(InvalidSettings), DisableDiscoveryEnumeration = true)]
    public void ValidationExplainsInvalidSettings(Action<SyncRoute> configure, string expectedMessage)
    {
        var route = Route(SyncTopology.OneToMany, ["phone"], ["tablet"]);
        configure(route);

        Assert.Contains(expectedMessage, Assert.Single(new RouteValidator().Validate(route)));
    }

    private static SyncRoute Route(SyncTopology topology, string[] sources, string[] targets) => new SyncRoute
    {
        Id = "route",
        Name = "Route",
        Topology = topology,
        SourceDeviceIds = sources,
        TargetDeviceIds = targets,
    };
}
