using Sequis.Insurance.Domain.Common;

namespace Sequis.Insurance.Domain.Entities;

/// <summary>
/// An authenticated API user. The plain-text password is never stored: only the
/// salted adaptive hash produced by <c>IPasswordHasher</c> is persisted.
/// </summary>
public sealed class User : Entity
{
    public const int UsernameMinLength = 3;
    public const int UsernameMaxLength = 50;

    public const string UserRole = "User";
    public const string DashboardViewerRole = "DashboardViewer";

    // Required by EF Core materialisation.
    private User()
    {
    }

    private User(string username, string passwordHash, IEnumerable<string> roles)
    {
        Username = username;
        NormalizedUsername = username.ToLowerInvariant();
        PasswordHash = passwordHash;
        Roles = roles.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
    }

    public string Username { get; private set; } = string.Empty;

    /// <summary>Case-insensitive login key. Stored lower-case so the unique index is case-insensitive.</summary>
    public string NormalizedUsername { get; private set; } = string.Empty;

    public string PasswordHash { get; private set; } = string.Empty;

    public DateTime? LastLoginAt { get; private set; }

    /// <summary>Roles granted to the user; persisted as a PostgreSQL <c>text[]</c> column.</summary>
    public List<string> Roles { get; private set; } = new();

    public static User Create(string username, string passwordHash, IEnumerable<string>? roles = null)
    {
        var trimmed = (username ?? string.Empty).Trim();
        return new User(trimmed, passwordHash, roles ?? new[] { UserRole });
    }

    public bool HasRole(string role) => Roles.Contains(role, StringComparer.OrdinalIgnoreCase);

    public void AddRole(string role)
    {
        if (!HasRole(role))
        {
            Roles.Add(role);
        }
    }

    public void RegisterSuccessfulLogin()
    {
        LastLoginAt = DateTime.UtcNow;
        MarkUpdated();
    }

    public void ChangePasswordHash(string passwordHash)
    {
        PasswordHash = passwordHash;
        MarkUpdated();
    }
}
