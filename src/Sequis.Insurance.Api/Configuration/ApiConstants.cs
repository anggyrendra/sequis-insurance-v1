namespace Sequis.Insurance.Api.Configuration;

/// <summary>Authorization policy names used across controllers.</summary>
public static class Policies
{
    /// <summary>
    /// Requires the <c>DashboardViewer</c> role. Newly registered users only receive the
    /// <c>User</c> role, so they get HTTP 403 from <c>/api/dashboard/summary</c> (Section 1.1).
    /// </summary>
    public const string DashboardAccess = "DashboardAccess";
}

/// <summary>Rate limiter policy names (Section 1.1 / 1.2 brute-force protection).</summary>
public static class RateLimitPolicies
{
    public const string Register = "auth-register";
    public const string Login = "auth-login";
    public const string Global = "global";
}

/// <summary>Settings controlling the fixed-window rate limiters.</summary>
public sealed class RateLimitingOptions
{
    public const string SectionName = "RateLimiting";

    /// <summary>Permitted registration requests per window, per client IP.</summary>
    public int RegisterPermitLimit { get; set; } = 10;

    /// <summary>Permitted login requests per window, per client IP.</summary>
    public int LoginPermitLimit { get; set; } = 10;

    /// <summary>Permitted requests per window for every other endpoint.</summary>
    public int GlobalPermitLimit { get; set; } = 300;

    /// <summary>Window length in seconds.</summary>
    public int WindowSeconds { get; set; } = 60;
}

/// <summary>CORS settings for the dashboard.</summary>
public sealed class CorsOptions
{
    public const string SectionName = "Cors";

    public const string PolicyName = "DashboardPolicy";

    /// <summary>Allowed origins. Empty means "allow any origin" (development convenience).</summary>
    public string[] AllowedOrigins { get; set; } = Array.Empty<string>();
}
