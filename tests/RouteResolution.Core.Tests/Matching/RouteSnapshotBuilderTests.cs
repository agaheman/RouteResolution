using FluentAssertions;
using RouteResolution.Core.Matching;
using RouteResolution.Core.Models;
using RouteResolution.Core.Tests.Builders;
using Xunit;

namespace RouteResolution.Core.Tests.Matching;

public sealed class RouteSnapshotBuilderTests
{
    // ── Tier 1 — Exact ─────────────────────────────────────────────────────────

    [Fact]
    public void Build_WithZeroVariableRoute_PlacesItInExactTier()
    {
        // Arrange
        var route = RouteEntryBuilder.New()
            .AsExact("api/payments/orders", "GET")
            .Build();

        // Act
        var snapshot = RouteSnapshotBuilder.Build(new[] { route });

        // Assert
        snapshot.ExactRoutes.Should().ContainKey(
            RouteSnapshotBuilder.ExactKey("GET", "api/payments/orders"));
        snapshot.SimpleRoutes.Should().BeEmpty();
        snapshot.ComplexRoutes.Should().BeEmpty();
        snapshot.TotalRouteCount.Should().Be(1);
    }

    [Fact]
    public void Build_ExactKey_IsCaseInsensitiveForMethodAndPath()
    {
        var route = RouteEntryBuilder.New().AsExact("API/Orders/List", "get").Build();
        var snapshot = RouteSnapshotBuilder.Build(new[] { route });

        // Both normalised keys must resolve to the same entry
        snapshot.ExactRoutes.Should().ContainKey("GET:api/orders/list");
    }

    [Fact]
    public void Build_DuplicateExactKey_FirstRouteWins()
    {
        var first  = RouteEntryBuilder.New().WithId(1).AsExact("api/orders", "GET").Build();
        var second = RouteEntryBuilder.New().WithId(2).AsExact("api/orders", "GET").Build();

        var snapshot = RouteSnapshotBuilder.Build(new[] { first, second });

        snapshot.ExactRoutes.Should().HaveCount(1);
        snapshot.ExactRoutes.Values.First().Id.Should().Be(1);
    }

    // ── Tier 2 — Simple Parameterized ─────────────────────────────────────────

    [Fact]
    public void Build_WithSingleGuidParam_PlacesItInSimpleTier()
    {
        var route = RouteEntryBuilder.New()
            .AsParameterized("api/orders/{id:guid}", "api/orders/{id}")
            .Build();

        var snapshot = RouteSnapshotBuilder.Build(new[] { route });

        snapshot.SimpleRoutes.Should().ContainKey(
            RouteSnapshotBuilder.SimpleKey("GET", route.SegmentCount));
        snapshot.ExactRoutes.Should().BeEmpty();
        snapshot.ComplexRoutes.Should().BeEmpty();
    }

    [Fact]
    public void Build_SimpleParams_BucketSortedByVariableCountAscending()
    {
        // More specific (fewer variables) should appear first in the bucket.
        var twoVars = RouteEntryBuilder.New()
            .AsParameterized("api/{sub}/{id:int}", "svc/{sub}/{id}")
            .WithId(2).Build();

        var oneVar = RouteEntryBuilder.New()
            .AsParameterized("api/orders/{id:int}", "svc/orders/{id}")
            .WithId(1).Build();

        var snapshot = RouteSnapshotBuilder.Build(new[] { twoVars, oneVar });

        var key    = RouteSnapshotBuilder.SimpleKey("GET", 3);
        var bucket = snapshot.SimpleRoutes[key];

        bucket.Should().HaveCount(2);
        bucket[0].Route.VariableCount.Should().BeLessThanOrEqualTo(bucket[1].Route.VariableCount,
            "lower variable count = more specific = should match first");
    }

    [Theory]
    [InlineData("api/orders/{id?}")]       // optional param
    [InlineData("api/orders/{**slug}")]     // catch-all
    [InlineData("api/{a:int:min(1)}")]      // compound constraint
    public void Build_ComplexRoutes_PlacedInComplexTier(string path)
    {
        var route = RouteEntryBuilder.New()
            .WithDownstreamPath(path)
            .WithDownstreamMethod("GET")
            .Build();

        var snapshot = RouteSnapshotBuilder.Build(new[] { route });

        snapshot.ComplexRoutes.Should().NotBeEmpty();
        snapshot.SimpleRoutes.Should().BeEmpty();
        snapshot.ExactRoutes.Should().BeEmpty();
    }

    // ── Snapshot metadata ──────────────────────────────────────────────────────

    [Fact]
    public void Build_EmptyList_ReturnsEmptySnapshot()
    {
        var snapshot = RouteSnapshotBuilder.Build(Array.Empty<RouteEntry>());

        snapshot.IsEmpty.Should().BeTrue();
        snapshot.TotalRouteCount.Should().Be(0);
    }

    [Fact]
    public void Build_TotalRouteCount_ReflectsAllTiers()
    {
        var exact   = RouteEntryBuilder.New().AsExact("api/a", "GET").WithId(1).Build();
        var simple  = RouteEntryBuilder.New().AsParameterized("api/b/{id:int}", "svc/b/{id}").WithId(2).Build();

        var snapshot = RouteSnapshotBuilder.Build(new[] { exact, simple });

        snapshot.TotalRouteCount.Should().Be(2);
    }

    [Fact]
    public void Build_BuiltAt_IsRecentUtcTimestamp()
    {
        var before   = DateTimeOffset.UtcNow.AddSeconds(-1);
        var snapshot = RouteSnapshotBuilder.Build(Array.Empty<RouteEntry>());
        var after    = DateTimeOffset.UtcNow.AddSeconds(1);

        snapshot.BuiltAt.Should().BeAfter(before).And.BeBefore(after);
    }

    // ── SimpleRouteEntry parsing ───────────────────────────────────────────────

    [Fact]
    public void Build_SimpleEntry_ParsesStaticAndVariableSegmentsCorrectly()
    {
        var route = RouteEntryBuilder.New()
            .AsParameterized("api/payments/{orderId:guid}/items/{itemId:int}",
                             "internal/payments/{orderId}/items/{itemId}", "POST")
            .Build();

        var snapshot = RouteSnapshotBuilder.Build(new[] { route });

        var key    = RouteSnapshotBuilder.SimpleKey("POST", route.SegmentCount);
        var entry  = snapshot.SimpleRoutes[key].Single();

        entry.StaticSegments[0].Should().Be("api");
        entry.StaticSegments[1].Should().Be("payments");
        entry.StaticSegments[2].Should().BeNull("it is a {orderId:guid} variable");
        entry.StaticSegments[3].Should().Be("items");
        entry.StaticSegments[4].Should().BeNull("it is a {itemId:int} variable");

        entry.Variables.Should().HaveCount(2);
        entry.Variables.First(v => v.Name == "orderId").TypeName.Should().Be("guid");
        entry.Variables.First(v => v.Name == "itemId").TypeName.Should().Be("int");
    }

    [Fact]
    public void Build_SimpleEntry_DefaultsToStringTypeWhenNoConstraint()
    {
        var route = RouteEntryBuilder.New()
            .AsParameterized("api/items/{name}", "svc/items/{name}")
            .Build();

        var snapshot = RouteSnapshotBuilder.Build(new[] { route });
        var key      = RouteSnapshotBuilder.SimpleKey("GET", route.SegmentCount);
        var entry    = snapshot.SimpleRoutes[key].Single();

        entry.Variables.Single().TypeName.Should().Be("string");
    }
}
