namespace Sequis.Insurance.Domain.Exceptions;

/// <summary>
/// Raised when a request is well-formed but breaks a business rule
/// (for example an illegal status transition). Maps to HTTP 400.
/// </summary>
public sealed class BusinessRuleException : DomainException
{
    public BusinessRuleException(string message) : base(message)
    {
    }
}
