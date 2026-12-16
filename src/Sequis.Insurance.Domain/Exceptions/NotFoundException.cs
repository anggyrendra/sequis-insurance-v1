namespace Sequis.Insurance.Domain.Exceptions;

/// <summary>Raised when a requested resource does not exist. Maps to HTTP 404.</summary>
public sealed class NotFoundException : DomainException
{
    public NotFoundException(string message) : base(message)
    {
    }

    public static NotFoundException For(string entity, object key) =>
        new($"{entity} with identifier '{key}' was not found.");
}
