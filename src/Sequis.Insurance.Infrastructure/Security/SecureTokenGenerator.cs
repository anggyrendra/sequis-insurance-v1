using System.Security.Cryptography;
using System.Text;
using Microsoft.IdentityModel.Tokens;
using Sequis.Insurance.Application.Abstractions.Security;

namespace Sequis.Insurance.Infrastructure.Security;

/// <summary>
/// Generates 256-bit cryptographically random refresh tokens and stores only their
/// SHA-256 hash, so the raw token never exists in the database.
/// </summary>
public sealed class SecureTokenGenerator : ITokenHasher
{
    private const int TokenByteLength = 32;

    public string GenerateRawToken() =>
        Base64UrlEncoder.Encode(RandomNumberGenerator.GetBytes(TokenByteLength));

    public string Hash(string rawToken)
    {
        ArgumentNullException.ThrowIfNull(rawToken);

        var digest = SHA256.HashData(Encoding.UTF8.GetBytes(rawToken));
        return Convert.ToHexString(digest).ToLowerInvariant();
    }
}
