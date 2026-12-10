using OrderManagement.Api.Filters;
using OrderManagement.SharedKernel;
using Shouldly;
using Xunit;

namespace OrderManagement.UnitTests.Idempotency;

public sealed class IdempotencyKeyTests
{
    [Theory]
    [InlineData("0193a5b0-7c1e-7b7a-9f0e-3a4b5c6d7e8f")]
    [InlineData("a")]
    [InlineData("order:2026-12-10_retry.1")]
    public void ValidKey_IsAccepted(string header)
    {
        IdempotencyKey.TryParse(header, required: true, out var key, out var errorCode).ShouldBeTrue();
        key.ShouldBe(header);
        errorCode.ShouldBeNull();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void MissingKey_IsAnErrorOnlyWhenRequired(string? header)
    {
        IdempotencyKey.TryParse(header, required: true, out _, out var errorCode).ShouldBeFalse();
        errorCode.ShouldBe(ErrorCodes.IdempotencyKeyRequired);

        IdempotencyKey.TryParse(header, required: false, out var key, out errorCode).ShouldBeTrue();
        key.ShouldBeNull();
        errorCode.ShouldBeNull();
    }

    [Theory]
    [InlineData("has space")]
    [InlineData("semi;colon")]
    [InlineData("a,b")]
    [InlineData("new\nline")]
    [InlineData("kunci-é")]
    public void MalformedKey_IsInvalid_WhetherRequiredOrNot(string header)
    {
        foreach (var required in new[] { true, false })
        {
            IdempotencyKey.TryParse(header, required, out var key, out var errorCode).ShouldBeFalse();
            key.ShouldBeNull();
            errorCode.ShouldBe(ErrorCodes.IdempotencyKeyInvalid);
        }
    }

    [Fact]
    public void Length_IsLimitedTo100()
    {
        IdempotencyKey.TryParse(new string('k', 100), required: true, out _, out _).ShouldBeTrue();
        IdempotencyKey.TryParse(new string('k', 101), required: true, out _, out var errorCode).ShouldBeFalse();
        errorCode.ShouldBe(ErrorCodes.IdempotencyKeyInvalid);
    }
}
