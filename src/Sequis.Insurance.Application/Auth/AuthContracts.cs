using System.ComponentModel.DataAnnotations;

namespace Sequis.Insurance.Application.Auth;

/// <summary>Payload for <c>POST /api/auth/register</c>.</summary>
public sealed class RegisterRequest
{
    /// <summary>3-50 characters: letters, digits, dot, underscore or hyphen.</summary>
    /// <example>reviewer</example>
    public string? Username { get; set; }

    /// <summary>8-128 characters containing at least one letter and one digit.</summary>
    /// <example>Passw0rd!123</example>
    public string? Password { get; set; }
}

/// <summary>Payload for <c>POST /api/auth/login</c>.</summary>
public sealed class LoginRequest
{
    /// <example>reviewer</example>
    public string? Username { get; set; }

    /// <example>Passw0rd!123</example>
    public string? Password { get; set; }
}

/// <summary>Payload for <c>POST /api/auth/refresh</c> and <c>POST /api/auth/logout</c>.</summary>
public sealed class RefreshTokenRequest
{
    /// <summary>The opaque refresh token previously issued by the API.</summary>
    public string? RefreshToken { get; set; }
}

/// <summary>Returned by registration. Never contains a password hash or tokens.</summary>
public sealed class UserResponse
{
    public Guid Id { get; init; }

    public string Username { get; init; } = string.Empty;

    public DateTime CreatedAt { get; init; }

    public IReadOnlyCollection<string> Roles { get; init; } = Array.Empty<string>();
}

/// <summary>Returned by login and refresh.</summary>
public sealed class TokenResponse
{
    public string AccessToken { get; init; } = string.Empty;

    public string RefreshToken { get; init; } = string.Empty;

    /// <summary>Always <c>Bearer</c>.</summary>
    public string TokenType { get; init; } = "Bearer";

    /// <summary>UTC instant at which the access token stops being valid (ISO 8601).</summary>
    public DateTime ExpiresAt { get; init; }

    /// <summary>Access token lifetime in seconds, for client-side refresh scheduling.</summary>
    public int ExpiresIn { get; init; }

    /// <summary>UTC instant at which the refresh token stops being valid (ISO 8601).</summary>
    public DateTime RefreshTokenExpiresAt { get; init; }
}
