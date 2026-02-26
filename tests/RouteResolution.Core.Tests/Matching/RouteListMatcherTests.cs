using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using RouteResolution.Core.Abstractions;
using RouteResolution.Core.Matching;
using RouteResolution.Core.Models;
using RouteResolution.Core.Tests.Builders;
using Xunit;

namespace RouteResolution.Core.Tests.Matching;

public sealed class RouteListMatcherTests
{
    // ── Helpers ────────────────────────────────────────────────────────────────

    private static RouteListMatcher CreateMatcher(RouteSnapshot snapshot)
    {
        var loader = Substitute.For<IRouteListLoader>();
        loader.CurrentSnapshot.Returns(snapshot);
        return new RouteListMatcher(loader, NullLogger<RouteListMatcher>.Instance);
    }

    private static RouteListMatcher CreateMatcherWithRoutes(params RouteEntry[] routes)
    {
        var snapshot = RouteSnapshotBuilder.Build(routes);
        return CreateMatcher(snapshot);
    }

    private static RouteListMatcher CreateEmptyMatcher()
        => CreateMatcher(RouteSnapshot.Empty);

    // ── Not-initialized guard ──────────────────────────────────────────────────

    [Fact]
    public void Match_WhenSnapshotIsEmpty_ReturnsNotInitialized()
    {
        var result = CreateEmptyMatcher().Match("/api/orders", "GET");

        result.Should().BeOfType<RouteMatchResult.NotInitialized>();
    }

    // ── Tier 1 — Exact ─────────────────────────────────────────────────────────

    [Fact]
    public void Match_ExactRoute_ReturnsFound()
    {
        var route   = RouteEntryBuilder.New().AsExact("api/payments/orders", "GET").Build();
        var matcher = CreateMatcherWithRoutes(route);

        var result = matcher.Match("/api/payments/orders", "GET");

        result.Should().BeOfType<RouteMatchResult.Found>()
            .Which.Route.Should().Be(route);
    }

    [Theory]
    [InlineData("/API/PAYMENTS/ORDERS", "get")]
    [InlineData("/api/payments/orders", "GET")]
    [InlineData("/API/payments/orders", "Get")]
    public void Match_ExactRoute_IsCaseInsensitiveForMethodAndPath(string path, string method)
    {
        var route   = RouteEntryBuilder.New().AsExact("api/payments/orders", "GET").Build();
        var matcher = CreateMatcherWithRoutes(route);

        var result = matcher.Match(path, method);

        result.Should().BeOfType<RouteMatchResult.Found>();
    }

    [Fact]
    public void Match_ExactRoute_WithDifferentMethod_ReturnsNotFound()
    {
        var route   = RouteEntryBuilder.New().AsExact("api/orders", "GET").Build();
        var matcher = CreateMatcherWithRoutes(route);

        var result = matcher.Match("/api/orders", "POST");

        result.Should().BeOfType<RouteMatchResult.NotFound>();
    }

    [Fact]
    public void Match_ExactRoute_ResolvedUpstreamPath_StripsAndNormalizesSlashes()
    {
        var route = RouteEntryBuilder.New()
            .AsExact("api/orders", "GET")
            .WithUpstreamPath("internal/orders")
            .Build();

        var matcher = CreateMatcherWithRoutes(route);
        var result  = (RouteMatchResult.Found)matcher.Match("/api/orders", "GET");

        result.ResolvedUpstreamPath.Should().Be("/internal/orders");
    }

    // ── Tier 2 — Simple Parameterized ─────────────────────────────────────────

    [Fact]
    public void Match_GuidParameter_ExtractsAndSubstitutesIntoUpstreamPath()
    {
        var orderId = Guid.NewGuid();
        var route   = RouteEntryBuilder.New()
            .AsParameterized("api/orders/{orderId:guid}", "internal/orders/{orderId}")
            .Build();

        var matcher = CreateMatcherWithRoutes(route);
        var result  = matcher.Match($"/api/orders/{orderId}", "GET");

        result.Should().BeOfType<RouteMatchResult.Found>()
            .Which.ResolvedUpstreamPath.Should().Be($"/internal/orders/{orderId}");
    }

    [Fact]
    public void Match_IntParameter_AcceptsValidIntegerSegment()
    {
        var route   = RouteEntryBuilder.New()
            .AsParameterized("api/items/{id:int}", "svc/items/{id}")
            .Build();

        var result = CreateMatcherWithRoutes(route).Match("/api/items/42", "GET");

        result.Should().BeOfType<RouteMatchResult.Found>()
            .Which.ResolvedUpstreamPath.Should().Be("/svc/items/42");
    }

    [Fact]
    public void Match_IntParameter_RejectsNonIntegerSegment()
    {
        var route   = RouteEntryBuilder.New()
            .AsParameterized("api/items/{id:int}", "svc/items/{id}")
            .Build();

        var result = CreateMatcherWithRoutes(route).Match("/api/items/not-a-number", "GET");

        result.Should().BeOfType<RouteMatchResult.NotFound>();
    }

    [Fact]
    public void Match_MultipleParams_AllTokensSubstitutedInUpstreamPath()
    {
        var orderId = Guid.NewGuid();
        var route   = RouteEntryBuilder.New()
            .AsParameterized(
                "api/payments/{subsystem}/{orderId:guid}/items/{itemId:int}",
                "svc/{subsystem}/orders/{orderId}/line-items/{itemId}", "GET")
            .WithSubsystem("Payments")
            .Build();

        var path   = $"/api/payments/Payments/{orderId}/items/7";
        var result = CreateMatcherWithRoutes(route).Match(path, "GET");

        result.Should().BeOfType<RouteMatchResult.Found>()
            .Which.ResolvedUpstreamPath.Should().Be($"/svc/Payments/orders/{orderId}/line-items/7");
    }

    [Fact]
    public void Match_StringParameter_AcceptsAnySegmentValue()
    {
        var route  = RouteEntryBuilder.New()
            .AsParameterized("api/catalog/{category}", "svc/catalog/{category}")
            .Build();

        var result = CreateMatcherWithRoutes(route).Match("/api/catalog/electronics", "GET");

        result.Should().BeOfType<RouteMatchResult.Found>()
            .Which.ResolvedUpstreamPath.Should().Be("/svc/catalog/electronics");
    }

    // ── Tier 1 wins over Tier 2 when both could match ─────────────────────────

    [Fact]
    public void Match_WhenExactAndParameterizedBothPresent_ExactWins()
    {
        var exact       = RouteEntryBuilder.New().WithId(1).AsExact("api/orders/new", "GET").Build();
        var paramRoute  = RouteEntryBuilder.New().WithId(2)
            .AsParameterized("api/orders/{id}", "svc/orders/{id}").Build();

        var matcher = CreateMatcherWithRoutes(exact, paramRoute);
        var result  = (RouteMatchResult.Found)matcher.Match("/api/orders/new", "GET");

        result.Route.Id.Should().Be(1, "exact match should win over parameterized");
    }

    // ── NotFound ───────────────────────────────────────────────────────────────

    [Fact]
    public void Match_NoMatchingRoute_ReturnsNotFound()
    {
        var route   = RouteEntryBuilder.New().AsExact("api/orders", "GET").Build();
        var matcher = CreateMatcherWithRoutes(route);

        var result = matcher.Match("/api/completely-different", "GET");

        result.Should().BeOfType<RouteMatchResult.NotFound>()
            .Which.Path.Should().Be("/api/completely-different");
    }

    // ── RouteMatchResult helpers ───────────────────────────────────────────────

    [Fact]
    public void Found_TryGetFound_ReturnsTrue_AndPopulatesOutputs()
    {
        var route   = RouteEntryBuilder.New().AsExact("api/orders", "GET").Build();
        var matcher = CreateMatcherWithRoutes(route);

        var result = matcher.Match("/api/orders", "GET");

        var success = result.TryGetFound(
            out var matchedRoute,
            out var resolvedPath,
            out var resolvedMethod);

        success.Should().BeTrue();
        matchedRoute.Should().Be(route);
        resolvedPath.Should().NotBeNullOrEmpty();
        resolvedMethod.Should().Be("GET");
    }

    [Fact]
    public void NotFound_TryGetFound_ReturnsFalse()
    {
        var matcher = CreateMatcherWithRoutes(
            RouteEntryBuilder.New().AsExact("api/orders", "GET").Build());

        var result  = matcher.Match("/api/does-not-exist", "GET");
        var success = result.TryGetFound(out _, out _, out _);

        success.Should().BeFalse();
    }

    // ── Constructor guards ─────────────────────────────────────────────────────

    [Fact]
    public void Constructor_NullLoader_Throws()
    {
        var act = () => new RouteListMatcher(null!, NullLogger<RouteListMatcher>.Instance);
        act.Should().Throw<ArgumentNullException>().WithParameterName("loader");
    }

    [Fact]
    public void Constructor_NullLogger_Throws()
    {
        var loader = Substitute.For<IRouteListLoader>();
        var act    = () => new RouteListMatcher(loader, null!);
        act.Should().Throw<ArgumentNullException>().WithParameterName("logger");
    }
}
