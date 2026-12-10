using System.Text.Json;
using FluentValidation;
using Microsoft.EntityFrameworkCore;
using Npgsql;
using OrderManagement.Identity.Domain;
using OrderManagement.Orders.Domain;
using OrderManagement.Products.Domain;
using OrderManagement.SharedKernel;
using OrderManagement.SharedKernel.Exceptions;

namespace OrderManagement.Api.ErrorHandling;

/// <summary>The single table that decides which HTTP status and error code an exception becomes.</summary>
public static class ExceptionProblemMapper
{
    public const int ClientClosedRequest = 499;

    private const string ConflictDetail = "The resource was changed by another request. Reload it and try again.";

    public static ProblemDescriptor Map(Exception exception, bool includeInternalDetails)
    {
        ArgumentNullException.ThrowIfNull(exception);
        return exception switch
        {
            ValidationException e => Validation(ValidationErrors.ToDictionary(e.Errors)),
            BadHttpRequestException { StatusCode: StatusCodes.Status400BadRequest } or JsonException => new(
                StatusCodes.Status400BadRequest, ErrorCodes.MalformedRequest, "Malformed request", "The request body or parameters could not be read."),
            BadHttpRequestException e => new(e.StatusCode, HttpErrorCodes.ForStatus(e.StatusCode), "Bad request", "The request could not be processed."),
            NotFoundException e => new(StatusCodes.Status404NotFound, e.ErrorCode, "Resource not found", e.Message),
            ConcurrencyConflictException e => new(
                StatusCodes.Status409Conflict, e.ErrorCode, "Concurrency conflict", e.Message,
                e.CurrentVersion is null
                    ? null
                    : Meta(("currentStatus", e.CurrentStatus), ("currentVersion", e.CurrentVersion), ("lastChangedBy", e.LastChangedBy))),
            DbUpdateConcurrencyException => new(StatusCodes.Status409Conflict, ErrorCodes.ConcurrencyConflict, "Concurrency conflict", ConflictDetail),
            DuplicateResourceException e => new(StatusCodes.Status409Conflict, e.ErrorCode, "Duplicate resource", e.Message),
            PostgresException { SqlState: PostgresErrorCodes.UniqueViolation }
                or DbUpdateException { InnerException: PostgresException { SqlState: PostgresErrorCodes.UniqueViolation } } => new(
                StatusCodes.Status409Conflict, ErrorCodes.DuplicateResource, "Duplicate resource", "A resource with the same unique value already exists."),

            // Only reachable if an invariant slipped past the application and the database constraint caught it.
            PostgresException { SqlState: PostgresErrorCodes.CheckViolation } => new(
                StatusCodes.Status409Conflict, ErrorCodes.ConcurrencyConflict, "Concurrency conflict", ConflictDetail),
            InsufficientStockException e => new(
                StatusCodes.Status422UnprocessableEntity, e.ErrorCode, "Insufficient stock", e.Message,
                Meta(("productId", e.ProductId), ("requested", e.Requested), ("available", e.Available))),
            InvalidStatusTransitionException e => new(
                StatusCodes.Status422UnprocessableEntity, e.ErrorCode, "Invalid status transition", e.Message,
                Meta(
                    ("currentStatus", e.From.ToString()),
                    ("requestedStatus", e.To.ToString()),
                    ("allowedTransitions", OrderStatusTransitions.Allowed[e.From].Select(s => s.ToString()).ToArray()))),
            OrderNotCancellableException e => new(
                StatusCodes.Status422UnprocessableEntity, e.ErrorCode, "Order cannot be cancelled", e.Message,
                Meta(("currentStatus", e.Status.ToString()))),
            IdempotencyKeyReusedException e => new(StatusCodes.Status422UnprocessableEntity, e.ErrorCode, "Idempotency key reused", e.Message),
            AuthenticationFailedException e => new(StatusCodes.Status401Unauthorized, e.ErrorCode, "Authentication failed", e.Message),
            ForbiddenException e => new(
                StatusCodes.Status403Forbidden, e.ErrorCode, "Forbidden", e.Message, Meta(("requiredPermission", e.RequiredPermission))),
            AccountLockedException e => new(
                StatusCodes.Status429TooManyRequests, e.ErrorCode, "Account locked", e.Message, RetryAfter: e.RetryAfter),
            DomainException e => new(StatusCodes.Status422UnprocessableEntity, e.ErrorCode, "Business rule violated", e.Message),
            _ => new(
                StatusCodes.Status500InternalServerError, ErrorCodes.InternalError, "Internal server error",
                includeInternalDetails ? exception.ToString() : "An unexpected error occurred. Quote the correlation ID when reporting it."),
        };
    }

    public static ProblemDescriptor Validation(IReadOnlyDictionary<string, string[]> errors) => new(
        StatusCodes.Status400BadRequest, ErrorCodes.ValidationFailed, "Validation failed", "One or more fields are invalid.", Errors: errors);

    private static Dictionary<string, object?> Meta(params (string Key, object? Value)[] entries) =>
        entries.ToDictionary(e => e.Key, e => e.Value, StringComparer.Ordinal);
}
