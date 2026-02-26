using FluentAssertions;
using RouteResolution.Core.Matching;
using Xunit;

namespace RouteResolution.Core.Tests.Matching;

/// <summary>
/// Tests the type-parsing logic inside <see cref="SimpleParameterizedTier"/>.
/// </summary>
public sealed class TypedValueParserTests
{
    [Theory]
    [InlineData("int",     "42",         true,  42)]
    [InlineData("int32",   "-1",         true,  -1)]
    [InlineData("int",     "abc",        false, null)]
    [InlineData("long",    "9999999999", true,  9999999999L)]
    [InlineData("int64",   "0",          true,  0L)]
    [InlineData("decimal", "3.14",       true,  null)]    // parsed but boxed — just check success
    [InlineData("double",  "2.718",      true,  null)]
    [InlineData("bool",    "true",       true,  true)]
    [InlineData("boolean", "false",      true,  false)]
    [InlineData("bool",    "notbool",    false, null)]
    [InlineData("string",  "hello",      true,  "hello")]
    [InlineData("STRING",  "hello",      true,  "hello")]  // type name is case-insensitive
    [InlineData("unknown", "anything",   true,  "anything")] // unknown → string fallback
    public void TryParseTypedValue_ReturnsExpectedResult(
        string typeName, string raw, bool expectedSuccess, object? expectedValue)
    {
        var success = SimpleParameterizedTier.TryParseTypedValue(raw, typeName, out var parsed);

        success.Should().Be(expectedSuccess);

        if (expectedSuccess && expectedValue is not null)
            parsed.Should().Be(expectedValue);
    }

    [Fact]
    public void TryParseTypedValue_Guid_ValidGuid_ReturnsTrue()
    {
        var guid    = Guid.NewGuid();
        var success = SimpleParameterizedTier.TryParseTypedValue(guid.ToString(), "guid", out var parsed);

        success.Should().BeTrue();
        parsed.Should().Be(guid);
    }

    [Fact]
    public void TryParseTypedValue_Guid_InvalidGuid_ReturnsFalse()
    {
        var success = SimpleParameterizedTier.TryParseTypedValue("not-a-guid", "guid", out _);
        success.Should().BeFalse();
    }
}
