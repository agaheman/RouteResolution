using System.Net;
using System.Net.Http.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Mvc.Testing;
using RouteResolution.SampleApp.Controllers;
using Xunit;

namespace RouteResolution.SampleApp.Tests;

/// <summary>
/// End-to-end tests against the real SampleApp host using <see cref="WebApplicationFactory{TEntryPoint}"/>.
/// Uses the in-memory repository configured in Program.cs (no DB required).
/// </summary>
public sealed class SampleAppEndToEndTests : IClassFixture<WebApplicationFactory<Program>>
{
    private readonly HttpClient _client;

    public SampleAppEndToEndTests(WebApplicationFactory<Program> factory)
    {
        _client = factory.CreateClient();
    }

    // ── /match endpoint ──────────────────────────────────────────────────────────

    [Fact]
    public async Task Match_ExactRoute_ReturnsFound_Tier1()
    {
        var r = await _client.GetAsync("/match?path=/api/payments/orders&method=GET");
        r.StatusCode.Should().Be(HttpStatusCode.OK);

        var dto = await r.Content.ReadFromJsonAsync<MatchResultDto>();
        dto!.Outcome.Should().Be("Found");
        dto.MatchTier.Should().Be("Tier1-Exact");
        dto.Subsystem.Should().Be("Payments");
        dto.ResolvedUpstreamPath.Should().Be("/internal/payments/orders");
    }

    [Fact]
    public async Task Match_GuidParam_ReturnsFound_Tier2_UpstreamPathSubstituted()
    {
        var id = Guid.NewGuid();
        var r  = await _client.GetAsync($"/match?path=/api/payments/orders/{id}&method=GET");
        r.StatusCode.Should().Be(HttpStatusCode.OK);

        var dto = await r.Content.ReadFromJsonAsync<MatchResultDto>();
        dto!.Outcome.Should().Be("Found");
        dto.MatchTier.Should().Be("Tier2-SimpleParameterized");
        dto.ResolvedUpstreamPath.Should().Be($"/internal/payments/orders/{id}");
        dto.VariableCount.Should().Be(1);
    }

    [Fact]
    public async Task Match_IntParam_CatalogProduct_Matches()
    {
        var r = await _client.GetAsync("/match?path=/api/catalog/products/42&method=GET");
        r.StatusCode.Should().Be(HttpStatusCode.OK);

        var dto = await r.Content.ReadFromJsonAsync<MatchResultDto>();
        dto!.Outcome.Should().Be("Found");
        dto.Subsystem.Should().Be("Catalog");
        dto.ResolvedUpstreamPath.Should().Be("/internal/catalog/products/42");
    }

    [Fact]
    public async Task Match_IntParam_NonIntValue_ReturnsNotFound()
    {
        var r = await _client.GetAsync("/match?path=/api/catalog/products/not-a-number&method=GET");
        r.StatusCode.Should().Be(HttpStatusCode.OK);

        var dto = await r.Content.ReadFromJsonAsync<MatchResultDto>();
        dto!.Outcome.Should().Be("NotFound");
    }

    [Fact]
    public async Task Match_StringSlug_CategoryReturnsFound()
    {
        var r = await _client.GetAsync("/match?path=/api/catalog/categories/electronics&method=GET");
        r.StatusCode.Should().Be(HttpStatusCode.OK);

        var dto = await r.Content.ReadFromJsonAsync<MatchResultDto>();
        dto!.Outcome.Should().Be("Found");
        dto.ResolvedUpstreamPath.Should().Be("/internal/catalog/categories/electronics");
    }

    [Fact]
    public async Task Match_NestedParams_OrderItems_BothSubstituted()
    {
        var orderId = Guid.NewGuid();
        var r = await _client.GetAsync($"/match?path=/api/payments/orders/{orderId}/items/7&method=GET");
        r.StatusCode.Should().Be(HttpStatusCode.OK);

        var dto = await r.Content.ReadFromJsonAsync<MatchResultDto>();
        dto!.Outcome.Should().Be("Found");
        dto.ResolvedUpstreamPath.Should().Be($"/internal/payments/orders/{orderId}/line-items/7");
        dto.VariableCount.Should().Be(2);
    }

    [Theory]
    [InlineData("GET")]
    [InlineData("PUT")]
    [InlineData("DELETE")]
    public async Task Match_SamePath_DifferentMethods_AllResolve(string method)
    {
        var id = Guid.NewGuid();
        var r  = await _client.GetAsync($"/match?path=/api/payments/orders/{id}&method={method}");
        r.StatusCode.Should().Be(HttpStatusCode.OK);

        var dto = await r.Content.ReadFromJsonAsync<MatchResultDto>();
        dto!.Outcome.Should().Be("Found", $"method {method} should match the route");
    }

    [Fact]
    public async Task Match_UnknownPath_ReturnsNotFound()
    {
        var r = await _client.GetAsync("/match?path=/api/totally/unknown&method=GET");
        r.StatusCode.Should().Be(HttpStatusCode.OK);

        var dto = await r.Content.ReadFromJsonAsync<MatchResultDto>();
        dto!.Outcome.Should().Be("NotFound");
        dto.Error.Should().NotBeNullOrEmpty();
    }

    [Fact]
    public async Task Match_WrongMethodOnExistingPath_ReturnsNotFound()
    {
        var r = await _client.GetAsync("/match?path=/api/payments/health&method=DELETE");
        r.StatusCode.Should().Be(HttpStatusCode.OK);

        var dto = await r.Content.ReadFromJsonAsync<MatchResultDto>();
        dto!.Outcome.Should().Be("NotFound");
    }

    [Fact]
    public async Task Match_QueryStringInPath_IgnoredByMatcher()
    {
        var r = await _client.GetAsync("/match?path=/api/payments/orders?page=1%26size=20&method=GET");
        r.StatusCode.Should().Be(HttpStatusCode.OK);

        // The matcher ignores query strings — path part still matches
        var dto = await r.Content.ReadFromJsonAsync<MatchResultDto>();
        dto!.Outcome.Should().Be("Found");
    }

    [Fact]
    public async Task Match_UserRoles_NestedGuidPath()
    {
        var userId = Guid.NewGuid();
        var r = await _client.GetAsync($"/match?path=/api/identity/users/{userId}/roles&method=GET");
        r.StatusCode.Should().Be(HttpStatusCode.OK);

        var dto = await r.Content.ReadFromJsonAsync<MatchResultDto>();
        dto!.Outcome.Should().Be("Found");
        dto.ResolvedUpstreamPath.Should().Be($"/internal/identity/users/{userId}/assigned-roles");
    }

    // ── /admin/routes endpoint ────────────────────────────────────────────────────

    [Fact]
    public async Task AdminStats_SnapshotIsNonEmpty()
    {
        var r = await _client.GetAsync("/admin/routes/stats");
        r.StatusCode.Should().Be(HttpStatusCode.OK);

        var dto = await r.Content.ReadFromJsonAsync<SnapshotStatsDto>();
        dto!.IsEmpty.Should().BeFalse();
        dto.TotalRoutes.Should().BeGreaterThan(0);
        dto.ExactRoutes.Should().BeGreaterThan(0);
        dto.SimpleRoutes.Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task AdminListAll_ReturnsAllRegisteredRoutes()
    {
        var r = await _client.GetAsync("/admin/routes");
        r.StatusCode.Should().Be(HttpStatusCode.OK);

        var routes = await r.Content.ReadFromJsonAsync<List<MatchedRouteDto>>();
        routes.Should().NotBeNullOrEmpty();
        routes!.Count.Should().BeGreaterThan(10);
    }

    [Fact]
    public async Task AdminReload_Returns200_WithFreshSnapshot()
    {
        var r = await _client.PostAsync("/admin/routes/reload", null);
        r.StatusCode.Should().Be(HttpStatusCode.OK);

        var dto = await r.Content.ReadFromJsonAsync<SnapshotStatsDto>();
        dto!.TotalRoutes.Should().BeGreaterThan(0);
        dto.BuiltAt.Should().BeAfter(DateTimeOffset.UtcNow.AddMinutes(-1));
    }

    // ── /gateway endpoint ─────────────────────────────────────────────────────────

    [Fact]
    public async Task Gateway_ExactRoute_ReturnsForwardDto()
    {
        var r = await _client.GetAsync("/gateway/api/payments/orders");
        r.StatusCode.Should().Be(HttpStatusCode.OK);

        var dto = await r.Content.ReadFromJsonAsync<GatewayForwardDto>();
        dto!.ResolvedUpstreamPath.Should().Be("/internal/payments/orders");
        dto.Subsystem.Should().Be("Payments");
    }

    [Fact]
    public async Task Gateway_GuidParam_ResolvedCorrectly()
    {
        var id = Guid.NewGuid();
        var r  = await _client.GetAsync($"/gateway/api/payments/orders/{id}");
        r.StatusCode.Should().Be(HttpStatusCode.OK);

        var dto = await r.Content.ReadFromJsonAsync<GatewayForwardDto>();
        dto!.ResolvedUpstreamPath.Should().Be($"/internal/payments/orders/{id}");
    }

    [Fact]
    public async Task Gateway_UnknownRoute_Returns404()
    {
        var r = await _client.GetAsync("/gateway/api/totally/unknown");
        r.StatusCode.Should().Be(HttpStatusCode.NotFound);
    }

    // ── Concurrent requests ────────────────────────────────────────────────────────

    [Fact]
    public async Task Concurrent_30Requests_AllReturn200()
    {
        var tasks = Enumerable.Range(0, 30)
            .Select(_ => _client.GetAsync("/match?path=/api/payments/orders&method=GET"))
            .ToList();

        var responses = await Task.WhenAll(tasks);

        responses.Should().AllSatisfy(r =>
            r.StatusCode.Should().Be(HttpStatusCode.OK));
    }
}
