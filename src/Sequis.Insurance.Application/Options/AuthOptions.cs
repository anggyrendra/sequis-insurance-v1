namespace Sequis.Insurance.Application.Options;

/// <summary>
/// JWT settings bound from configuration (appsettings + environment variables).
/// The signing key is validated at startup: the application refuses to start when
/// it is missing or shorter than <see cref="MinimumSigningKeyLength"/> characters.
/// </summary>
public sealed class JwtOptions
{
    public const string SectionName = "Jwt";
    public const int MinimumSigningKeyLength = 32;

    public string Issuer { get; set; } = "Sequis.Insurance.Api";

    public string Audience { get; set; } = "Sequis.Insurance.Clients";

    /// <summary>HMAC-SHA256 signing secret. Supply through configuration, never in source control.</summary>
    public string SigningKey { get; set; } = string.Empty;

    /// <summary>Access token lifetime in minutes (recommended: 15).</summary>
    public int AccessTokenMinutes { get; set; } = 15;

    /// <summary>Clock skew tolerated during lifetime validation.</summary>
    public int ClockSkewSeconds { get; set; } = 30;

    public bool IsSigningKeyValid =>
        !string.IsNullOrWhiteSpace(SigningKey) && SigningKey.Length >= MinimumSigningKeyLength;
}

/// <summary>Refresh token lifetime settings.</summary>
public sealed class RefreshTokenOptions
{
    public const string SectionName = "RefreshToken";

    /// <summary>Refresh token lifetime in days (recommended: 7).</summary>
    public int LifetimeDays { get; set; } = 7;
}
