using Microsoft.Extensions.Logging;
using Sequis.Insurance.Application.Abstractions.Persistence;
using Sequis.Insurance.Application.Abstractions.Security;
using Sequis.Insurance.Application.Options;
using Sequis.Insurance.Domain.Entities;
using Sequis.Insurance.Domain.Exceptions;

namespace Sequis.Insurance.Application.Auth;

/// <summary>
/// Implements registration, login, refresh-token rotation and logout.
/// Refresh tokens are opaque, stored only as SHA-256 hashes and rotated on every use;
/// replaying a rotated token revokes the entire token family for that user (Section 1.4).
/// </summary>
public sealed class AuthService : IAuthService
{
    private readonly IUserRepository _users;
    private readonly IRefreshTokenRepository _refreshTokens;
    private readonly IPasswordHasher _passwordHasher;
    private readonly ITokenHasher _tokenHasher;
    private readonly IJwtTokenService _jwtTokenService;
    private readonly IUnitOfWork _unitOfWork;
    private readonly IDateTimeProvider _clock;
    private readonly JwtOptions _jwtOptions;
    private readonly RefreshTokenOptions _refreshOptions;
    private readonly ILogger<AuthService> _logger;

    public AuthService(
        IUserRepository users,
        IRefreshTokenRepository refreshTokens,
        IPasswordHasher passwordHasher,
        ITokenHasher tokenHasher,
        IJwtTokenService jwtTokenService,
        IUnitOfWork unitOfWork,
        IDateTimeProvider clock,
        JwtOptions jwtOptions,
        RefreshTokenOptions refreshOptions,
        ILogger<AuthService> logger)
    {
        _users = users;
        _refreshTokens = refreshTokens;
        _passwordHasher = passwordHasher;
        _tokenHasher = tokenHasher;
        _jwtTokenService = jwtTokenService;
        _unitOfWork = unitOfWork;
        _clock = clock;
        _jwtOptions = jwtOptions;
        _refreshOptions = refreshOptions;
        _logger = logger;
    }

    public async Task<UserResponse> RegisterAsync(RegisterRequest request, CancellationToken cancellationToken = default)
    {
        var username = request.Username!.Trim();

        if (await _users.UsernameExistsAsync(username, cancellationToken))
        {
            _logger.LogInformation("Registration rejected: username {Username} already exists", username);
            throw new ConflictException("The username is already taken.");
        }

        var passwordHash = _passwordHasher.Hash(request.Password!);
        var user = User.Create(username, passwordHash, new[] { User.UserRole });

        await _users.AddAsync(user, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Registered user {UserId} ({Username})", user.Id, user.Username);

        return new UserResponse
        {
            Id = user.Id,
            Username = user.Username,
            CreatedAt = user.CreatedAt,
            Roles = user.Roles
        };
    }

    public async Task<TokenResponse> LoginAsync(LoginRequest request, CancellationToken cancellationToken = default)
    {
        var user = await _users.GetByUsernameAsync(request.Username!.Trim(), cancellationToken);

        // Always run the hasher so a missing user and a wrong password take similar time.
        // The hasher performs equivalent work for an empty/malformed hash and returns false.
        var passwordMatches = _passwordHasher.Verify(request.Password!, user?.PasswordHash ?? string.Empty);

        if (user is null || !passwordMatches)
        {
            _logger.LogWarning("Failed login attempt for username {Username}", request.Username);
            throw new UnauthorizedException(UnauthorizedException.InvalidCredentialsMessage);
        }

        user.RegisterSuccessfulLogin();
        var response = await IssueTokensAsync(user, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("User {UserId} logged in", user.Id);
        return response;
    }

    public async Task<TokenResponse> RefreshAsync(RefreshTokenRequest request, CancellationToken cancellationToken = default)
    {
        var now = _clock.UtcNow;
        var tokenHash = _tokenHasher.Hash(request.RefreshToken!);
        var stored = await _refreshTokens.GetByHashAsync(tokenHash, cancellationToken);

        if (stored is null)
        {
            throw new UnauthorizedException(UnauthorizedException.InvalidRefreshTokenMessage);
        }

        if (stored.IsRevoked)
        {
            // Token replay: assume compromise and revoke every active token for the user.
            await _refreshTokens.RevokeAllForUserAsync(stored.UserId, now, cancellationToken);
            await _unitOfWork.SaveChangesAsync(cancellationToken);

            _logger.LogWarning(
                "Refresh token replay detected for user {UserId}; all refresh tokens revoked",
                stored.UserId);

            throw new UnauthorizedException(UnauthorizedException.InvalidRefreshTokenMessage);
        }

        if (stored.IsExpired(now))
        {
            throw new UnauthorizedException(UnauthorizedException.InvalidRefreshTokenMessage);
        }

        var user = await _users.GetByIdAsync(stored.UserId, cancellationToken)
                   ?? throw new UnauthorizedException(UnauthorizedException.InvalidRefreshTokenMessage);

        var newRawToken = _tokenHasher.GenerateRawToken();
        var newTokenHash = _tokenHasher.Hash(newRawToken);
        var refreshExpiresAt = now.AddDays(_refreshOptions.LifetimeDays);

        stored.Revoke(now, newTokenHash);
        await _refreshTokens.AddAsync(
            RefreshToken.Issue(user.Id, newTokenHash, refreshExpiresAt),
            cancellationToken);

        var accessToken = _jwtTokenService.CreateAccessToken(user);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Rotated refresh token for user {UserId}", user.Id);

        return BuildTokenResponse(accessToken, newRawToken, refreshExpiresAt);
    }

    public async Task LogoutAsync(RefreshTokenRequest request, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.RefreshToken))
        {
            return;
        }

        var tokenHash = _tokenHasher.Hash(request.RefreshToken);
        var stored = await _refreshTokens.GetByHashAsync(tokenHash, cancellationToken);

        if (stored is null || stored.IsRevoked)
        {
            // Idempotent: logging out twice, or with an unknown token, is not an error.
            return;
        }

        stored.Revoke(_clock.UtcNow);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("User {UserId} logged out", stored.UserId);
    }

    private async Task<TokenResponse> IssueTokensAsync(User user, CancellationToken cancellationToken)
    {
        var rawRefreshToken = _tokenHasher.GenerateRawToken();
        var refreshExpiresAt = _clock.UtcNow.AddDays(_refreshOptions.LifetimeDays);

        await _refreshTokens.AddAsync(
            RefreshToken.Issue(user.Id, _tokenHasher.Hash(rawRefreshToken), refreshExpiresAt),
            cancellationToken);

        var accessToken = _jwtTokenService.CreateAccessToken(user);
        return BuildTokenResponse(accessToken, rawRefreshToken, refreshExpiresAt);
    }

    private TokenResponse BuildTokenResponse(AccessToken accessToken, string rawRefreshToken, DateTime refreshExpiresAt) =>
        new()
        {
            AccessToken = accessToken.Value,
            RefreshToken = rawRefreshToken,
            TokenType = "Bearer",
            ExpiresAt = accessToken.ExpiresAt,
            // The token service reads the clock a few microseconds before this line does, so the
            // remaining lifetime is 899.99... seconds rather than a clean 900. Round instead of
            // truncating, otherwise a 15-minute token advertises itself as 899 seconds.
            ExpiresIn = (int)Math.Max(
                0,
                Math.Round(
                    (accessToken.ExpiresAt - _clock.UtcNow).TotalSeconds,
                    MidpointRounding.AwayFromZero)),
            RefreshTokenExpiresAt = refreshExpiresAt
        };

}
