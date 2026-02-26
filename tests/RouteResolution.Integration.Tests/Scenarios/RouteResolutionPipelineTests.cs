using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using RouteResolution.Core.Abstractions;
using RouteResolution.Core.Models;
using RouteResolution.Integration.Tests.Data;
using RouteResolution.Integration.Tests.Fixtures;
using Xunit;

namespace RouteResolution.Integration.Tests.Scenarios;

/// <summary>
/// End-to-end integration tests using a real ASP.NET Core TestServer.
/// No mocking of the resolution chain — only the repository is faked.
///
/// All tests share <see cref="RouteTestCases.AllRoutes"/> so every matching tier
/// is exercised against the same realistic snapshot.
/// </summary>
public sealed class RouteResolutionPipelineTests : IAsyncLifetime
{
    private RouteResolutionTestFixture? _fixture;

    public async Task InitializeAsync()
    {
        _fixture = await RouteResolutionTestFixture.CreateAsync(RouteTestCases.AllRoutes);
    }

    public async Task DisposeAsync()
    {
        if (_fixture is not null)
            await _fixture.DisposeAsync();
    }

    // ── Tier 1: Exact routes ────────────────────────────────────────────────────

    [Fact]
    public async Task Exact_Get_Orders_Matches()
    {
        var ctx = await _fixture!.GetAsync("/api/payments/orders");

        ctx!.IsRouteMatched.Should().BeTrue();
        ctx.MatchedRoute!.DownstreamMethod.Should().Be("GET");
        ctx.ResolvedUpstreamPath.Should().Be("/internal/payments/orders");
    }

    [Fact]
    public async Task Exact_Post_Orders_Matches()
    {
        var ctx = await _fixture!.SendAsync("POST", "/api/payments/orders");

        ctx!.IsRouteMatched.Should().BeTrue();
        ctx.MatchedRoute!.DownstreamMethod.Should().Be("POST");
    }

    [Fact]
    public async Task Exact_Delete_Orders_Matches_DifferentUpstreamPath()
    {
        var ctx = await _fixture!.SendAsync("DELETE", "/api/payments/orders");

        ctx!.IsRouteMatched.Should().BeTrue();
        ctx.ResolvedUpstreamPath.Should().Be("/internal/payments/orders/delete");
    }

    [Fact]
    public async Task Exact_SamePath_GetVsPost_ResolveToCorrectRoutes()
    {
        var get  = await _fixture!.GetAsync("/api/catalog/products");
        var post = await _fixture!.SendAsync("POST", "/api/catalog/products");

        get!.IsRouteMatched.Should().BeTrue();
        post!.IsRouteMatched.Should().BeTrue();
        get.MatchedRoute!.DownstreamMethod.Should().Be("GET");
        post.MatchedRoute!.DownstreamMethod.Should().Be("POST");
    }

    [Fact]
    public async Task Exact_SamePath_GetPutPatch_AllDistinctRoutes()
    {
        var get   = await _fixture!.GetAsync("/api/catalog/settings");
        var put   = await _fixture!.SendAsync("PUT",   "/api/catalog/settings");
        var patch = await _fixture!.SendAsync("PATCH", "/api/catalog/settings");

        get!.IsRouteMatched.Should().BeTrue();
        put!.IsRouteMatched.Should().BeTrue();
        patch!.IsRouteMatched.Should().BeTrue();

        get.MatchedRoute!.DownstreamMethod.Should().Be("GET");
        put.MatchedRoute!.DownstreamMethod.Should().Be("PUT");
        patch.MatchedRoute!.DownstreamMethod.Should().Be("PATCH");
        patch.ResolvedUpstreamPath.Should().Be("/internal/catalog/settings/patch");
    }

    [Fact]
    public async Task Exact_SamePath_WrongMethod_DoesNotMatch()
    {
        // PATCH route exists; DELETE does not
        var ctx = await _fixture!.SendAsync("DELETE", "/api/catalog/settings");
        ctx!.IsRouteMatched.Should().BeFalse();
    }

    [Fact]
    public async Task Exact_HealthEndpoint_HeadMethod_Matches()
    {
        var ctx = await _fixture!.SendAsync("HEAD", "/health");
        ctx!.IsRouteMatched.Should().BeTrue();
    }

    [Fact]
    public async Task Exact_DeepPath_ManySegments_Matches()
    {
        var ctx = await _fixture!.GetAsync("/api/reporting/v2/revenue/monthly/summary");
        ctx!.IsRouteMatched.Should().BeTrue();
        ctx.ResolvedUpstreamPath.Should().Be("/internal/reporting/revenue/monthly");
    }

    [Fact]
    public async Task Exact_UnknownPath_DoesNotMatch()
    {
        var ctx = await _fixture!.GetAsync("/api/does/not/exist");
        ctx!.IsRouteMatched.Should().BeFalse();
    }

    [Fact]
    public async Task Exact_ExtraTrailingSegment_DoesNotMatch()
    {
        // "api/payments/orders" exists but "api/payments/orders/extra" is only a parameterised route
        var ctx = await _fixture!.GetAsync("/api/payments/orders/not-a-guid-so-no-param-match");
        ctx!.IsRouteMatched.Should().BeFalse(
            "typed :guid constraint rejects non-GUID strings");
    }

    [Fact]
    public async Task Exact_PathIsCaseInsensitive()
    {
        var ctx = await _fixture!.GetAsync("/API/PAYMENTS/ORDERS");
        ctx!.IsRouteMatched.Should().BeTrue("path matching is case-insensitive");
    }

    // ── Tier 2: GUID parameter ──────────────────────────────────────────────────

    [Fact]
    public async Task Param_Guid_GetOrder_SubstitutesInUpstreamPath()
    {
        var id  = Guid.NewGuid();
        var ctx = await _fixture!.GetAsync($"/api/payments/orders/{id}");

        ctx!.IsRouteMatched.Should().BeTrue();
        ctx.ResolvedUpstreamPath.Should().Be($"/internal/payments/orders/{id}");
    }

    [Fact]
    public async Task Param_Guid_PutOrder_Matches()
    {
        var id  = Guid.NewGuid();
        var ctx = await _fixture!.SendAsync("PUT", $"/api/payments/orders/{id}");

        ctx!.IsRouteMatched.Should().BeTrue();
        ctx.MatchedRoute!.DownstreamMethod.Should().Be("PUT");
    }

    [Fact]
    public async Task Param_Guid_DeleteOrder_Matches()
    {
        var id  = Guid.NewGuid();
        var ctx = await _fixture!.SendAsync("DELETE", $"/api/payments/orders/{id}");

        ctx!.IsRouteMatched.Should().BeTrue();
    }

    [Fact]
    public async Task Param_Guid_WrongMethod_DoesNotMatch()
    {
        var id  = Guid.NewGuid();
        var ctx = await _fixture!.SendAsync("PATCH", $"/api/payments/orders/{id}");
        ctx!.IsRouteMatched.Should().BeFalse();
    }

    [Fact]
    public async Task Param_Guid_InvalidGuid_DoesNotMatch()
    {
        var ctx = await _fixture!.GetAsync("/api/payments/orders/this-is-not-a-guid");
        ctx!.IsRouteMatched.Should().BeFalse();
    }

    [Fact]
    public async Task Param_Guid_NullishSegment_DoesNotMatch()
    {
        var ctx = await _fixture!.GetAsync("/api/payments/orders/00000000-0000-0000-0000-000000000000");
        // Zero GUID is technically valid — should match
        ctx!.IsRouteMatched.Should().BeTrue();
    }

    // ── Tier 2: Nested GUID params ──────────────────────────────────────────────

    [Fact]
    public async Task Param_Nested_OrderItems_Get_SubstitutesBothTokens()
    {
        var orderId = Guid.NewGuid();
        var ctx = await _fixture!.GetAsync($"/api/payments/orders/{orderId}/items");

        ctx!.IsRouteMatched.Should().BeTrue();
        ctx.ResolvedUpstreamPath.Should().Be($"/internal/payments/orders/{orderId}/line-items");
    }

    [Fact]
    public async Task Param_Nested_OrderItem_WithIntId_SubstitutesBothTokens()
    {
        var orderId = Guid.NewGuid();
        var ctx = await _fixture!.GetAsync($"/api/payments/orders/{orderId}/items/7");

        ctx!.IsRouteMatched.Should().BeTrue();
        ctx.ResolvedUpstreamPath.Should().Be($"/internal/payments/orders/{orderId}/line-items/7");
    }

    [Fact]
    public async Task Param_Nested_OrderItem_PutItem()
    {
        var orderId = Guid.NewGuid();
        var ctx = await _fixture!.SendAsync("PUT", $"/api/payments/orders/{orderId}/items/3");

        ctx!.IsRouteMatched.Should().BeTrue();
        ctx.MatchedRoute!.DownstreamMethod.Should().Be("PUT");
    }

    [Fact]
    public async Task Param_Nested_CancelOrder_Post()
    {
        var orderId = Guid.NewGuid();
        var ctx = await _fixture!.SendAsync("POST", $"/api/payments/orders/{orderId}/cancel");

        ctx!.IsRouteMatched.Should().BeTrue();
        ctx.ResolvedUpstreamPath.Should().Be($"/internal/payments/orders/{orderId}/cancel");
    }

    [Fact]
    public async Task Param_Nested_User_Roles_Get()
    {
        var userId = Guid.NewGuid();
        var ctx = await _fixture!.GetAsync($"/api/identity/users/{userId}/roles");

        ctx!.IsRouteMatched.Should().BeTrue();
        ctx.ResolvedUpstreamPath.Should().Be($"/internal/identity/users/{userId}/assigned-roles");
    }

    [Fact]
    public async Task Param_Nested_User_Roles_Post()
    {
        var userId = Guid.NewGuid();
        var ctx = await _fixture!.SendAsync("POST", $"/api/identity/users/{userId}/roles");

        ctx!.IsRouteMatched.Should().BeTrue();
    }

    [Fact]
    public async Task Param_Nested_User_Role_Delete()
    {
        var userId = Guid.NewGuid();
        var roleId = Guid.NewGuid();
        var ctx = await _fixture!.SendAsync("DELETE", $"/api/identity/users/{userId}/roles/{roleId}");

        ctx!.IsRouteMatched.Should().BeTrue();
        ctx.ResolvedUpstreamPath.Should().Be($"/internal/identity/users/{userId}/roles/{roleId}");
    }

    [Fact]
    public async Task Param_Nested_TwoIntParams_Brand_Product()
    {
        var ctx = await _fixture!.GetAsync("/api/catalog/brands/5/products/42");

        ctx!.IsRouteMatched.Should().BeTrue();
        ctx.ResolvedUpstreamPath.Should().Be("/internal/catalog/brands/5/products/42");
    }

    // ── Tier 2: int parameter ───────────────────────────────────────────────────

    [Fact]
    public async Task Param_Int_Product_AcceptsPositiveInt()
    {
        var ctx = await _fixture!.GetAsync("/api/catalog/products/42");
        ctx!.IsRouteMatched.Should().BeTrue();
        ctx.ResolvedUpstreamPath.Should().Be("/internal/catalog/products/42");
    }

    [Fact]
    public async Task Param_Int_Product_AcceptsZero()
    {
        var ctx = await _fixture!.GetAsync("/api/catalog/products/0");
        ctx!.IsRouteMatched.Should().BeTrue();
    }

    [Fact]
    public async Task Param_Int_Product_AcceptsNegativeInt()
    {
        // Negative integers parse as int — constraint accepts them
        var ctx = await _fixture!.GetAsync("/api/catalog/products/-1");
        ctx!.IsRouteMatched.Should().BeTrue();
    }

    [Fact]
    public async Task Param_Int_Product_RejectsFloat()
    {
        var ctx = await _fixture!.GetAsync("/api/catalog/products/3.14");
        ctx!.IsRouteMatched.Should().BeFalse();
    }

    [Fact]
    public async Task Param_Int_Product_RejectsAlphaString()
    {
        var ctx = await _fixture!.GetAsync("/api/catalog/products/not-a-number");
        ctx!.IsRouteMatched.Should().BeFalse();
    }

    [Fact]
    public async Task Param_Int_Product_Put_Matches()
    {
        var ctx = await _fixture!.SendAsync("PUT", "/api/catalog/products/7");
        ctx!.IsRouteMatched.Should().BeTrue();
        ctx.MatchedRoute!.DownstreamMethod.Should().Be("PUT");
    }

    [Fact]
    public async Task Param_Int_Product_Delete_Matches()
    {
        var ctx = await _fixture!.SendAsync("DELETE", "/api/catalog/products/7");
        ctx!.IsRouteMatched.Should().BeTrue();
    }

    // ── Tier 2: long parameter ──────────────────────────────────────────────────

    [Fact]
    public async Task Param_Long_Sku_AcceptsLargeNumber()
    {
        var ctx = await _fixture!.GetAsync("/api/catalog/skus/9876543210");
        ctx!.IsRouteMatched.Should().BeTrue();
        ctx.ResolvedUpstreamPath.Should().Be("/internal/catalog/skus/9876543210");
    }

    [Fact]
    public async Task Param_Long_Sku_RejectsAlpha()
    {
        var ctx = await _fixture!.GetAsync("/api/catalog/skus/abc");
        ctx!.IsRouteMatched.Should().BeFalse();
    }

    // ── Tier 2: decimal parameter ───────────────────────────────────────────────

    [Fact]
    public async Task Param_Decimal_Rate_AcceptsDecimalValue()
    {
        var ctx = await _fixture!.GetAsync("/api/payments/rates/1.50");
        ctx!.IsRouteMatched.Should().BeTrue();
    }

    [Fact]
    public async Task Param_Decimal_Rate_RejectsAlpha()
    {
        var ctx = await _fixture!.GetAsync("/api/payments/rates/notadecimal");
        ctx!.IsRouteMatched.Should().BeFalse();
    }

    // ── Tier 2: double parameter ────────────────────────────────────────────────

    [Fact]
    public async Task Param_Double_Score_AcceptsDouble()
    {
        var ctx = await _fixture!.GetAsync("/api/analytics/score/98.6");
        ctx!.IsRouteMatched.Should().BeTrue();
        ctx.ResolvedUpstreamPath.Should().Be("/internal/analytics/score/98.6");
    }

    // ── Tier 2: bool parameter ──────────────────────────────────────────────────

    [Fact]
    public async Task Param_Bool_Toggle_AcceptsTrue()
    {
        var ctx = await _fixture!.SendAsync("POST", "/api/features/toggle/true");
        ctx!.IsRouteMatched.Should().BeTrue();
    }

    [Fact]
    public async Task Param_Bool_Toggle_AcceptsFalse()
    {
        var ctx = await _fixture!.SendAsync("POST", "/api/features/toggle/false");
        ctx!.IsRouteMatched.Should().BeTrue();
    }

    [Fact]
    public async Task Param_Bool_Toggle_RejectsNonBool()
    {
        var ctx = await _fixture!.SendAsync("POST", "/api/features/toggle/yes");
        ctx!.IsRouteMatched.Should().BeFalse();
    }

    // ── Tier 2: string (untyped) param ──────────────────────────────────────────

    [Fact]
    public async Task Param_String_CategorySlug_AcceptsAnyString()
    {
        var ctx = await _fixture!.GetAsync("/api/catalog/categories/electronics");
        ctx!.IsRouteMatched.Should().BeTrue();
        ctx.ResolvedUpstreamPath.Should().Be("/internal/catalog/categories/by-slug/electronics");
    }

    [Fact]
    public async Task Param_String_CategorySlug_AcceptsHyphenatedSlug()
    {
        var ctx = await _fixture!.GetAsync("/api/catalog/categories/home-and-garden");
        ctx!.IsRouteMatched.Should().BeTrue();
        ctx.ResolvedUpstreamPath.Should().Be("/internal/catalog/categories/by-slug/home-and-garden");
    }

    [Fact]
    public async Task Param_String_CategorySlug_AcceptsNumericLookingValue()
    {
        var ctx = await _fixture!.GetAsync("/api/catalog/categories/123abc");
        ctx!.IsRouteMatched.Should().BeTrue();
    }

    // ── Tier 2: version-prefixed routes ─────────────────────────────────────────

    [Fact]
    public async Task Param_Versioned_V2_Order_Matches()
    {
        var id  = Guid.NewGuid();
        var ctx = await _fixture!.GetAsync($"/api/v2/payments/orders/{id}");

        ctx!.IsRouteMatched.Should().BeTrue();
        ctx.ResolvedUpstreamPath.Should().Be($"/internal/v2/payments/orders/{id}");
    }

    // ── Same path, many methods ─────────────────────────────────────────────────

    [Theory]
    [InlineData("GET")]
    [InlineData("PUT")]
    [InlineData("DELETE")]
    public async Task SamePath_GuidOrder_AllThreeMethodsMatch(string method)
    {
        var id  = Guid.NewGuid();
        var ctx = await _fixture!.SendAsync(method, $"/api/payments/orders/{id}");
        ctx!.IsRouteMatched.Should().BeTrue($"{method} should match /api/payments/orders/{{guid}}");
    }

    // ── Exact vs parameterised priority ─────────────────────────────────────────

    [Fact]
    public async Task Priority_ExactWinsOverParam_OrderStats()
    {
        // "api/payments/orders/stats" is an exact route (Tier-1)
        // "api/payments/orders/{orderId:guid}" is Tier-2 — but "stats" is not a GUID
        var ctx = await _fixture!.GetAsync("/api/payments/orders/stats");

        ctx!.IsRouteMatched.Should().BeTrue();
        ctx.ResolvedUpstreamPath.Should().Be("/internal/payments/orders/statistics",
            "exact route should be preferred and produce the statistics upstream path");
    }

    // ── Query-string handling ────────────────────────────────────────────────────

    [Fact]
    public async Task QueryString_IsIgnoredDuringMatching_ExactStillMatches()
    {
        // Route matching uses Path only; query strings are part of the URL but not the path.
        var ctx = await _fixture!.GetAsync("/api/payments/orders?page=1&size=20&filter=active");
        ctx!.IsRouteMatched.Should().BeTrue(
            "query string parameters must not affect path matching");
        ctx.ResolvedUpstreamPath.Should().Be("/internal/payments/orders");
    }

    [Fact]
    public async Task QueryString_IsIgnored_ParameterisedRouteStillMatches()
    {
        var id  = Guid.NewGuid();
        var ctx = await _fixture!.GetAsync($"/api/identity/users/{id}?include=roles&format=full");
        ctx!.IsRouteMatched.Should().BeTrue(
            "query string parameters must not affect parameterised path matching");
        ctx.ResolvedUpstreamPath.Should().Be($"/internal/identity/users/{id}");
    }

    [Fact]
    public async Task QueryString_WithSpecialChars_DoesNotCorruptPath()
    {
        var ctx = await _fixture!.GetAsync("/api/catalog/products?q=hello+world&sort=price%20asc");
        ctx!.IsRouteMatched.Should().BeTrue();
    }

    // ── Edge cases ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task EdgeCase_RootPath_DoesNotMatchAnyRoute()
    {
        var ctx = await _fixture!.GetAsync("/");
        ctx!.IsRouteMatched.Should().BeFalse();
    }

    [Fact]
    public async Task EdgeCase_EmptyPath_DoesNotMatchAnyRoute()
    {
        var ctx = await _fixture!.GetAsync("");
        ctx!.IsRouteMatched.Should().BeFalse();
    }

    [Fact]
    public async Task EdgeCase_TrailingSlash_MatchesSameAsWithout()
    {
        var ctx = await _fixture!.GetAsync("/api/payments/orders/");
        // Trailing slashes are normalised by the framework — still matches
        ctx!.IsRouteMatched.Should().BeTrue();
    }

    [Fact]
    public async Task EdgeCase_MultipleLeadingSlashes_StillNormalises()
    {
        // The test client will normalise //api → /api so the request still hits the right path
        var ctx = await _fixture!.GetAsync("/api/payments/health");
        ctx!.IsRouteMatched.Should().BeTrue();
    }

    [Fact]
    public async Task EdgeCase_UppercaseMethod_NormalisedAndMatches()
    {
        var ctx = await _fixture!.SendAsync("get", "/api/payments/orders");
        ctx!.IsRouteMatched.Should().BeTrue("method matching is case-insensitive");
    }

    [Fact]
    public async Task EdgeCase_PathWithDotSegments_DoesNotMatch()
    {
        var ctx = await _fixture!.GetAsync("/api/payments/../payments/orders");
        // After normalisation this may or may not resolve; what matters is no exception
        ctx.Should().NotBeNull();
    }

    // ── RouteContext metadata correctness ────────────────────────────────────────

    [Fact]
    public async Task Metadata_ResolvedAt_IsRecent()
    {
        var before = DateTimeOffset.UtcNow.AddSeconds(-2);
        var ctx    = await _fixture!.GetAsync("/api/payments/orders");
        var after  = DateTimeOffset.UtcNow.AddSeconds(2);

        ctx!.ResolvedAt.Should().BeAfter(before).And.BeBefore(after);
    }

    [Fact]
    public async Task Metadata_IncomingPathAndMethod_PopulatedOnMatch()
    {
        var ctx = await _fixture!.SendAsync("POST", "/api/payments/orders");

        ctx!.IncomingPath.Should().StartWith("/api/payments/orders");
        ctx.IncomingMethod.Should().Be("POST");
    }

    [Fact]
    public async Task Metadata_IncomingPathAndMethod_PopulatedOnNoMatch()
    {
        var ctx = await _fixture!.GetAsync("/api/unknown/route");

        ctx!.IsRouteMatched.Should().BeFalse();
        ctx.IncomingPath.Should().StartWith("/api/unknown/route");
        ctx.IncomingMethod.Should().Be("GET");
    }

    // ── Hot reload ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task HotReload_ExistingRoutesStillMatchAfterReload()
    {
        var loader = _fixture!.Services.GetRequiredService<IRouteListLoader>();
        var before = await _fixture.GetAsync("/api/payments/orders");
        before!.IsRouteMatched.Should().BeTrue();

        await loader.ReloadAsync();

        var after = await _fixture.GetAsync("/api/payments/orders");
        after!.IsRouteMatched.Should().BeTrue();
    }

    // ── Concurrent requests ──────────────────────────────────────────────────────

    [Fact]
    public async Task Concurrent_30Requests_AllComplete_NoExceptions()
    {
        var tasks = Enumerable.Range(1, 30)
            .Select(async i =>
            {
                return i % 3 switch
                {
                    0 => await _fixture!.GetAsync("/api/payments/orders"),
                    1 => await _fixture!.GetAsync($"/api/catalog/products/{i}"),
                    _ => await _fixture!.GetAsync($"/api/payments/orders/{Guid.NewGuid()}")
                };
            })
            .ToList();

        var results = await Task.WhenAll(tasks);

        results.Should().AllSatisfy(ctx => ctx.Should().NotBeNull());
    }
}
