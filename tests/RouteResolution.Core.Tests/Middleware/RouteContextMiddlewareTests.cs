using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using RouteResolution.Core.Abstractions;
using RouteResolution.Core.Context;
using RouteResolution.Core.Middleware;
using RouteResolution.Core.Models;
using RouteResolution.Core.Tests.Builders;
using Xunit;

namespace RouteResolution.Core.Tests.Middleware;

public sealed class RouteContextMiddlewareTests
{
    // ── Helpers ────────────────────────────────────────────────────────────────

    private static (RouteContextMiddleware Middleware, IRouteContextAccessor Accessor)
        CreateMiddleware(RouteMatchResult matchResult)
    {
        var matcher = Substitute.For<IRouteListMatcher>();
        matcher.Match(Arg.Any<string>(), Arg.Any<string>()).Returns(matchResult);

        var middleware = new RouteContextMiddleware(
            _ => Task.CompletedTask,
            matcher,
            NullLogger<RouteContextMiddleware>.Instance);

        return (middleware, new RouteContextAccessor());
    }

    private static HttpContext BuildHttpContext(string path, string method)
    {
        var ctx = new DefaultHttpContext();
        ctx.Request.Path   = path;
        ctx.Request.Method = method;
        return ctx;
    }

    // ── Found ──────────────────────────────────────────────────────────────────

    [Fact]
    public async Task InvokeAsync_WhenFound_PopulatesAccessorWithMatchedRoute()
    {
        var route  = RouteEntryBuilder.New().AsExact("api/orders", "GET").Build();
        var found  = new RouteMatchResult.Found(route, "/internal/orders", "GET");

        var (middleware, accessor) = CreateMiddleware(found);
        var httpCtx = BuildHttpContext("/api/orders", "GET");

        await middleware.InvokeAsync(httpCtx, accessor);

        accessor.RouteContext.Should().NotBeNull();
        accessor.RouteContext!.IsRouteMatched.Should().BeTrue();
        accessor.RouteContext.MatchedRoute.Should().Be(route);
        accessor.RouteContext.ResolvedUpstreamPath.Should().Be("/internal/orders");
        accessor.RouteContext.ResolvedUpstreamMethod.Should().Be("GET");
        accessor.RouteContext.IncomingPath.Should().Be("/api/orders");
        accessor.RouteContext.IncomingMethod.Should().Be("GET");
    }

    // ── NotFound ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task InvokeAsync_WhenNotFound_PopulatesAccessorWithNullMatchedRoute()
    {
        var notFound = new RouteMatchResult.NotFound("/api/missing", "GET");

        var (middleware, accessor) = CreateMiddleware(notFound);
        var httpCtx = BuildHttpContext("/api/missing", "GET");

        await middleware.InvokeAsync(httpCtx, accessor);

        accessor.RouteContext.Should().NotBeNull();
        accessor.RouteContext!.IsRouteMatched.Should().BeFalse();
        accessor.RouteContext.MatchedRoute.Should().BeNull();
        accessor.RouteContext.IncomingPath.Should().Be("/api/missing");
    }

    // ── NotInitialized ─────────────────────────────────────────────────────────

    [Fact]
    public async Task InvokeAsync_WhenNotInitialized_PopulatesAccessorWithEmptyContext()
    {
        var (middleware, accessor) = CreateMiddleware(new RouteMatchResult.NotInitialized());
        var httpCtx = BuildHttpContext("/api/orders", "GET");

        await middleware.InvokeAsync(httpCtx, accessor);

        accessor.RouteContext.Should().NotBeNull();
        accessor.RouteContext!.IsRouteMatched.Should().BeFalse();
    }

    // ── Error ──────────────────────────────────────────────────────────────────

    [Fact]
    public async Task InvokeAsync_WhenError_DoesNotThrow_AndSetsEmptyContext()
    {
        var error = new RouteMatchResult.Error("Something went wrong", new Exception("DB error"));

        var (middleware, accessor) = CreateMiddleware(error);
        var httpCtx = BuildHttpContext("/api/orders", "GET");

        var act = () => middleware.InvokeAsync(httpCtx, accessor);

        await act.Should().NotThrowAsync("middleware must never propagate matching errors");
        accessor.RouteContext.Should().NotBeNull();
    }

    // ── Next is always called ──────────────────────────────────────────────────

    [Fact]
    public async Task InvokeAsync_AlwaysCallsNext_RegardlessOfMatchResult()
    {
        var nextWasCalled = false;
        var matcher       = Substitute.For<IRouteListMatcher>();
        matcher.Match(Arg.Any<string>(), Arg.Any<string>())
               .Returns(new RouteMatchResult.NotFound("/x", "GET"));

        var middleware = new RouteContextMiddleware(
            _ => { nextWasCalled = true; return Task.CompletedTask; },
            matcher,
            NullLogger<RouteContextMiddleware>.Instance);

        await middleware.InvokeAsync(BuildHttpContext("/x", "GET"), new RouteContextAccessor());

        nextWasCalled.Should().BeTrue("middleware must not short-circuit the pipeline");
    }

    // ── Method normalisation ───────────────────────────────────────────────────

    [Theory]
    [InlineData("get",    "GET")]
    [InlineData("Post",   "POST")]
    [InlineData("DELETE", "DELETE")]
    public async Task InvokeAsync_NormalisesMethodToUpperCase(string inputMethod, string expectedMethod)
    {
        var route  = RouteEntryBuilder.New().AsExact("api/orders", "GET").Build();
        var found  = new RouteMatchResult.Found(route, "/internal/orders", expectedMethod);

        var (middleware, accessor) = CreateMiddleware(found);
        await middleware.InvokeAsync(BuildHttpContext("/api/orders", inputMethod), accessor);

        accessor.RouteContext!.IncomingMethod.Should().Be(expectedMethod);
    }

    // ── Constructor guards ─────────────────────────────────────────────────────

    [Fact]
    public void Constructor_NullNext_Throws()
    {
        var matcher = Substitute.For<IRouteListMatcher>();
        var act     = () => new RouteContextMiddleware(
            null!, matcher, NullLogger<RouteContextMiddleware>.Instance);

        act.Should().Throw<ArgumentNullException>().WithParameterName("next");
    }

    [Fact]
    public void Constructor_NullMatcher_Throws()
    {
        var act = () => new RouteContextMiddleware(
            _ => Task.CompletedTask, null!, NullLogger<RouteContextMiddleware>.Instance);

        act.Should().Throw<ArgumentNullException>().WithParameterName("matcher");
    }
}
