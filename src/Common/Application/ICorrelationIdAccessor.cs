namespace OrderManagement.Application.Abstractions;

/// <summary>Gives services the correlation ID of the current request without exposing HTTP types.</summary>
public interface ICorrelationIdAccessor
{
    string? CorrelationId { get; }
}
