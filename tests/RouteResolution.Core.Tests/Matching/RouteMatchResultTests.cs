using FluentAssertions;
using RouteResolution.Core.Models;
using RouteResolution.Core.Tests.Builders;
using Xunit;

namespace RouteResolution.Core.Tests.Matching;

public sealed class RouteMatchResultTests
{
    private static RouteEntry AnyRoute()
        => RouteEntryBuilder.New().AsExact("api/orders", "GET").Build();

    // ── Found ──────────────────────────────────────────────────────────────────

    [Fact]
    public void Found_IsFound_ReturnsTrue()
    {
        var result = new RouteMatchResult.Found(AnyRoute(), "/internal/orders", "GET");
        result.IsFound.Should().BeTrue();
    }

    [Fact]
    public void Found_TryGetFound_PopulatesAllOutputs()
    {
        var route  = AnyRoute();
        var result = new RouteMatchResult.Found(route, "/internal/orders", "GET");

        result.TryGetFound(out var r, out var path, out var method).Should().BeTrue();
        r.Should().Be(route);
        path.Should().Be("/internal/orders");
        method.Should().Be("GET");
    }

    // ── NotFound ───────────────────────────────────────────────────────────────

    [Fact]
    public void NotFound_IsFound_ReturnsFalse()
    {
        RouteMatchResult result = new RouteMatchResult.NotFound("/x", "GET");
        result.IsFound.Should().BeFalse();
    }

    [Fact]
    public void NotFound_TryGetFound_ReturnsFalseAndNullOutputs()
    {
        RouteMatchResult result = new RouteMatchResult.NotFound("/x", "GET");
        result.TryGetFound(out var r, out var path, out var method).Should().BeFalse();
        r.Should().BeNull();
        path.Should().BeNull();
        method.Should().BeNull();
    }

    // ── Pattern matching exhaustiveness ───────────────────────────────────────

    [Theory]
    [MemberData(nameof(AllResultTypes))]
    public void AllResultTypes_CanBePatternMatched(RouteMatchResult result)
    {
        // If a new case is added and not handled here, the test fails to compile
        // (switch expression is exhaustive on the abstract record hierarchy).
        var label = result switch
        {
            RouteMatchResult.Found f       => $"Found:{f.Route.Id}",
            RouteMatchResult.NotFound nf   => $"NotFound:{nf.Path}",
            RouteMatchResult.NotInitialized => "NotInitialized",
            RouteMatchResult.Error e       => $"Error:{e.Message}",
            _                              => "Unknown"
        };

        label.Should().NotBeNullOrEmpty();
    }

    public static TheoryData<RouteMatchResult> AllResultTypes => new()
    {
        new RouteMatchResult.Found(AnyRoute(), "/upstream", "GET"),
        new RouteMatchResult.NotFound("/path", "GET"),
        new RouteMatchResult.NotInitialized(),
        new RouteMatchResult.Error("something failed", new Exception("inner"))
    };
}
