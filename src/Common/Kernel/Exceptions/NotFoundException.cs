namespace OrderManagement.SharedKernel.Exceptions;

public sealed class NotFoundException(string errorCode, string resource, Guid id)
    : DomainException(errorCode, $"{resource} '{id}' was not found.")
{
    public Guid ResourceId { get; } = id;
}
