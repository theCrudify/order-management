using System.Text.Json;
using FluentValidation;
using FluentValidation.Results;
using Microsoft.AspNetCore.Http;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using OrderManagement.Api.ErrorHandling;
using OrderManagement.Domain.Exceptions;
using OrderManagement.Orders.Domain;
using OrderManagement.Products.Domain;
using OrderManagement.SharedKernel;
using OrderManagement.SharedKernel.Exceptions;
using Shouldly;
using Xunit;

namespace OrderManagement.UnitTests.Api;

public sealed class ExceptionProblemMapperTests
{
    private static readonly Guid s_id = Guid.NewGuid();

    public static TheoryData<Exception, int, string> Mappings() => new()
    {
        { new ValidationException([new ValidationFailure("Items[0].Quantity", "Quantity must be greater than 0.")]), 400, ErrorCodes.ValidationFailed },
        { new BadHttpRequestException("bad json"), 400, ErrorCodes.MalformedRequest },
        { new JsonException("bad json"), 400, ErrorCodes.MalformedRequest },
        { new BadHttpRequestException("too big", StatusCodes.Status413PayloadTooLarge), 413, HttpErrorCodes.PayloadTooLarge },
        { new NotFoundException(ErrorCodes.OrderNotFound, "Order", s_id), 404, ErrorCodes.OrderNotFound },
        { new NotFoundException(ErrorCodes.ProductNotFound, "Product", s_id), 404, ErrorCodes.ProductNotFound },
        { new ConcurrencyConflictException("changed"), 409, ErrorCodes.ConcurrencyConflict },
        { new DbUpdateConcurrencyException("changed"), 409, ErrorCodes.ConcurrencyConflict },
        { new DuplicateResourceException("dup"), 409, ErrorCodes.DuplicateResource },
        { new PostgresException("dup", "ERROR", "ERROR", PostgresErrorCodes.UniqueViolation), 409, ErrorCodes.DuplicateResource },
        { new PostgresException("check", "ERROR", "ERROR", PostgresErrorCodes.CheckViolation), 409, ErrorCodes.ConcurrencyConflict },
        { new InsufficientStockException(s_id, 10, 5), 422, ErrorCodes.InsufficientStock },
        { new InvalidStatusTransitionException(s_id, OrderStatus.Shipped, OrderStatus.Pending), 422, ErrorCodes.InvalidStatusTransition },
        { new OrderNotCancellableException(s_id, OrderStatus.Shipped), 422, ErrorCodes.OrderNotCancellable },
        { new IdempotencyKeyReusedException("key-1"), 422, ErrorCodes.IdempotencyKeyReused },
        { new InvalidOperationException("boom"), 500, ErrorCodes.InternalError },
        { new PostgresException("other", "ERROR", "ERROR", PostgresErrorCodes.SyntaxError), 500, ErrorCodes.InternalError },
    };

    [Theory]
    [MemberData(nameof(Mappings))]
    public void Map_ReturnsStatusAndCode(Exception exception, int expectedStatus, string expectedCode)
    {
        var problem = ExceptionProblemMapper.Map(exception, includeInternalDetails: false);

        problem.Status.ShouldBe(expectedStatus);
        problem.Code.ShouldBe(expectedCode);
        problem.Title.ShouldNotBeNullOrWhiteSpace();
        problem.Detail.ShouldNotBeNullOrWhiteSpace();
    }

    [Fact]
    public void Map_Validation_GroupsErrorsByCamelCasePath()
    {
        var exception = new ValidationException(
        [
            new ValidationFailure("Items[0].Quantity", "Quantity must be greater than 0."),
            new ValidationFailure("Items[0].Quantity", "Quantity is too large."),
            new ValidationFailure("ShippingAddress", "Shipping address is required."),
        ]);

        var errors = ExceptionProblemMapper.Map(exception, false).Errors.ShouldNotBeNull();

        errors.Keys.ShouldBe(["items[0].quantity", "shippingAddress"], ignoreOrder: true);
        errors["items[0].quantity"].Length.ShouldBe(2);
    }

    [Fact]
    public void Map_InsufficientStock_CarriesMeta()
    {
        var meta = ExceptionProblemMapper.Map(new InsufficientStockException(s_id, 10, 5), false).Meta.ShouldNotBeNull();

        meta["productId"].ShouldBe(s_id);
        meta["requested"].ShouldBe(10);
        meta["available"].ShouldBe(5);
    }

    [Fact]
    public void Map_InvalidTransition_CarriesStatusesAsText()
    {
        var meta = ExceptionProblemMapper.Map(new InvalidStatusTransitionException(s_id, OrderStatus.Shipped, OrderStatus.Pending), false).Meta.ShouldNotBeNull();

        meta["currentStatus"].ShouldBe("Shipped");
        meta["requestedStatus"].ShouldBe("Pending");
    }

    [Fact]
    public void Map_Unexpected_HidesInternalsUnlessAsked()
    {
        var exception = new InvalidOperationException("connection string leaked here");

        ExceptionProblemMapper.Map(exception, includeInternalDetails: false).Detail.ShouldNotContain("leaked");
        ExceptionProblemMapper.Map(exception, includeInternalDetails: true).Detail.ShouldContain("leaked");
    }
}
