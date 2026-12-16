namespace Sequis.Insurance.Domain.Exceptions;

/// <summary>
/// Base type for expected, business-level failures. The API layer maps each derived
/// exception to a specific HTTP status code, so controllers stay free of try/catch blocks.
/// </summary>
public abstract class DomainException : Exception
{
    protected DomainException(string message) : base(message)
    {
    }

    protected DomainException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
