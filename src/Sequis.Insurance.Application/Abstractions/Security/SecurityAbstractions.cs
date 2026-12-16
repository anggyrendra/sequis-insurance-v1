using Sequis.Insurance.Domain.Entities;

namespace Sequis.Insurance.Application.Abstractions.Security;

/// <summary>
/// Salted adaptive password hashing (PBKDF2-HMAC-SHA512 by default).
/// Implementations must be one-way and must embed the salt in the produced hash.
/// </summary>
public interface IPasswordHasher
{
    string Hash(string password);

    /// <summary>Constant-time verification of a candidate password against a stored hash.</summary>
    bool Verify(string password, string passwordHash);
}

/// <summary>Produces signed JWT access tokens.</summary>
public interface IJwtTokenService
{
    AccessToken CreateAccessToken(User user);
}

/// <summary>An issued access token together with its expiry.</summary>
public sealed record AccessToken(string Value, DateTime ExpiresAt);

/// <summary>
/// Hashes opaque refresh tokens before persistence so the raw value is never stored.
/// </summary>
public interface ITokenHasher
{
    string Hash(string rawToken);

    string GenerateRawToken();
}

/// <summary>Validates uploaded image bytes by inspecting magic bytes and decoding the payload.</summary>
public interface IImageContentValidator
{
    /// <summary>Maximum accepted payload size in bytes (5 MB).</summary>
    long MaxFileSizeBytes { get; }

    Task<Images.ImageValidationResult> ValidateAsync(
        Stream content,
        string? declaredFileName,
        CancellationToken cancellationToken = default);
}

/// <summary>Abstracts the clock so tests can control time (token expiry, timestamps).</summary>
public interface IDateTimeProvider
{
    DateTime UtcNow { get; }
}
