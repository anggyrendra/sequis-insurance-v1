using Sequis.Insurance.Domain.Common;

namespace Sequis.Insurance.Domain.Entities;

/// <summary>
/// A single opaque refresh token. Only the SHA-256 hash of the token is persisted,
/// so a database leak cannot be replayed against the API. Tokens are rotated on
/// every use; reuse of a rotated token revokes the whole chain for that user.
/// </summary>
public sealed class RefreshToken : Entity
{
    // Required by EF Core materialisation.
    private RefreshToken()
    {
    }

    private RefreshToken(Guid userId, string tokenHash, DateTime expiresAt)
    {
        UserId = userId;
        TokenHash = tokenHash;
        ExpiresAt = expiresAt;
    }

    public Guid UserId { get; private set; }

    public User? User { get; private set; }

    public string TokenHash { get; private set; } = string.Empty;

    public DateTime ExpiresAt { get; private set; }

    public DateTime? RevokedAt { get; private set; }

    /// <summary>Hash of the token that replaced this one during rotation (audit trail).</summary>
    public string? ReplacedByTokenHash { get; private set; }

    public bool IsRevoked => RevokedAt.HasValue;

    public bool IsExpired(DateTime utcNow) => utcNow >= ExpiresAt;

    public bool IsActive(DateTime utcNow) => !IsRevoked && !IsExpired(utcNow);

    public static RefreshToken Issue(Guid userId, string tokenHash, DateTime expiresAt) =>
        new(userId, tokenHash, expiresAt);

    public void Revoke(DateTime utcNow, string? replacedByTokenHash = null)
    {
        if (IsRevoked)
        {
            return;
        }

        RevokedAt = utcNow;
        ReplacedByTokenHash = replacedByTokenHash;
        MarkUpdated();
    }
}
