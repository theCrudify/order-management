using OrderManagement.Api.Filters;
using Shouldly;
using Xunit;

namespace OrderManagement.UnitTests.Api;

public sealed class ETagHelperTests
{
    [Theory]
    [InlineData("\"3\"", 3)]
    [InlineData("W/\"3\"", 3)]
    [InlineData("  \"12\"  ", 12)]
    public void TryParseVersion_ReadsStrongAndWeakTags(string header, int expected)
    {
        ETagHelper.TryParseVersion(header, out var version).ShouldBeTrue();
        version.ShouldBe(expected);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void TryParseVersion_TreatsAMissingHeaderAsNoCondition(string? header)
    {
        ETagHelper.TryParseVersion(header, out var version).ShouldBeTrue();
        version.ShouldBeNull();
    }

    [Theory]
    [InlineData("3")]
    [InlineData("\"abc\"")]
    [InlineData("\"\"")]
    [InlineData("\"0\"")]
    [InlineData("\"-1\"")]
    [InlineData("\"3")]
    [InlineData("*")]
    [InlineData("\"1\", \"2\"")]
    [InlineData("\"99999999999\"")]
    public void TryParseVersion_RejectsAnythingElse(string header)
    {
        ETagHelper.TryParseVersion(header, out var version).ShouldBeFalse();
        version.ShouldBeNull();
    }

    [Fact]
    public void Format_RoundTrips()
    {
        ETagHelper.TryParseVersion(ETagHelper.Format(7), out var version).ShouldBeTrue();
        version.ShouldBe(7);
    }
}
