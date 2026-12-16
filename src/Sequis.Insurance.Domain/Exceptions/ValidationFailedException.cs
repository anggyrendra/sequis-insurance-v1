namespace Sequis.Insurance.Domain.Exceptions;

/// <summary>
/// Raised when input fails validation. Carries a field-keyed error dictionary that the
/// API serialises into the RFC 7807 <c>errors</c> object. Maps to HTTP 400.
/// </summary>
public sealed class ValidationFailedException : DomainException
{
    public ValidationFailedException(string message) : base(message)
    {
        Errors = new Dictionary<string, string[]> { ["request"] = new[] { message } };
    }

    public ValidationFailedException(IReadOnlyDictionary<string, string[]> errors)
        : base("One or more validation errors occurred.")
    {
        Errors = errors;
    }

    public IReadOnlyDictionary<string, string[]> Errors { get; }
}
