namespace Sequis.Insurance.Application.Auth;

/// <summary>Authentication use cases (Section 1).</summary>
public interface IAuthService
{
    /// <summary>Creates a user. Never returns tokens. Throws <c>ConflictException</c> when the username is taken.</summary>
    Task<UserResponse> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken = default);

    /// <summary>Verifies credentials and issues an access/refresh token pair.</summary>
    Task<TokenResponse> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default);

    /// <summary>Rotates a refresh token and issues a new token pair.</summary>
    Task<TokenResponse> RefreshAsync(RefreshTokenRequest request, CancellationToken cancellationToken = default);

    /// <summary>Revokes the supplied refresh token. Idempotent.</summary>
    Task LogoutAsync(RefreshTokenRequest request, CancellationToken cancellationToken = default);
}
