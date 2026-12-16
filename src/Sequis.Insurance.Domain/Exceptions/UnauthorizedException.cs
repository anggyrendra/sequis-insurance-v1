namespace Sequis.Insurance.Domain.Exceptions;

/// <summary>
/// Raised when credentials or tokens are missing, invalid, expired or revoked.
/// Maps to HTTP 401 with a deliberately generic message so callers cannot
/// distinguish "unknown user" from "wrong password".
/// </summary>
public sealed class UnauthorizedException : DomainException
{
    public const string InvalidCredentialsMessage = "Invalid username or password.";
    public const string InvalidRefreshTokenMessage = "The refresh token is invalid or has expired.";

    public UnauthorizedException(string message) : base(message)
    {
    }
}
