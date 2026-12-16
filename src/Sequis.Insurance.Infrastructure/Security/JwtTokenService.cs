using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;
using Microsoft.IdentityModel.Tokens;
using Sequis.Insurance.Application.Abstractions.Security;
using Sequis.Insurance.Application.Options;
using Sequis.Insurance.Domain.Entities;

namespace Sequis.Insurance.Infrastructure.Security;

/// <summary>
/// Issues HMAC-SHA256 signed JWT access tokens.
/// Every token carries a <c>token_type=access</c> claim so a refresh token (or any
/// other token type) presented as a bearer token is rejected by the API.
/// </summary>
public sealed class JwtTokenService : IJwtTokenService
{
    /// <summary>Claim that distinguishes access tokens from other token types.</summary>
    public const string TokenTypeClaim = "token_type";

    public const string AccessTokenType = "access";

    private readonly JwtOptions _options;
    private readonly IDateTimeProvider _clock;

    public JwtTokenService(JwtOptions options, IDateTimeProvider clock)
    {
        _options = options;
        _clock = clock;
    }

    public AccessToken CreateAccessToken(User user)
    {
        var now = _clock.UtcNow;
        var expiresAt = now.AddMinutes(_options.AccessTokenMinutes);

        var claims = new List<Claim>
        {
            new(JwtRegisteredClaimNames.Sub, user.Id.ToString()),
            new(JwtRegisteredClaimNames.Jti, Guid.NewGuid().ToString("N")),
            new(JwtRegisteredClaimNames.Iat, new DateTimeOffset(now).ToUnixTimeSeconds().ToString(), ClaimValueTypes.Integer64),
            new(ClaimTypes.NameIdentifier, user.Id.ToString()),
            new("name", user.Username),
            new(TokenTypeClaim, AccessTokenType)
        };

        foreach (var role in user.Roles)
        {
            claims.Add(new Claim("roles", role));
        }

        var signingKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(_options.SigningKey));
        var credentials = new SigningCredentials(signingKey, SecurityAlgorithms.HmacSha256);

        var token = new JwtSecurityToken(
            issuer: _options.Issuer,
            audience: _options.Audience,
            claims: claims,
            notBefore: now,
            expires: expiresAt,
            signingCredentials: credentials);

        var handler = new JwtSecurityTokenHandler();
        return new AccessToken(handler.WriteToken(token), expiresAt);
    }
}
