namespace Sequis.Insurance.Domain.Exceptions;

/// <summary>Raised when an operation violates a uniqueness rule. Maps to HTTP 409.</summary>
public sealed class ConflictException : DomainException
{
    public ConflictException(string message) : base(message)
    {
    }
}
