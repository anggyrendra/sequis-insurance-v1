namespace Sequis.Insurance.Domain.Exceptions;

/// <summary>Raised when an uploaded payload exceeds the configured limit. Maps to HTTP 413.</summary>
public sealed class PayloadTooLargeException : DomainException
{
    public PayloadTooLargeException(string message) : base(message)
    {
    }
}
