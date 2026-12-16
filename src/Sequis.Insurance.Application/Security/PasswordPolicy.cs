using System.Text.RegularExpressions;

namespace Sequis.Insurance.Application.Security;

/// <summary>
/// Single source of truth for the username and password rules in Section 1.1.
/// Both the FluentValidation validators and the unit tests use these helpers so the
/// rules can never drift apart.
/// </summary>
public static partial class PasswordPolicy
{
    public const int PasswordMinLength = 8;
    public const int PasswordMaxLength = 128;

    public const int UsernameMinLength = 3;
    public const int UsernameMaxLength = 50;

    /// <summary>Letters, digits, dot, underscore or hyphen, 3-50 characters.</summary>
    [GeneratedRegex("^[A-Za-z0-9._-]{3,50}$", RegexOptions.Compiled)]
    private static partial Regex UsernameRegex();

    /// <summary>Returns the list of policy violations for a password (empty when valid).</summary>
    public static IReadOnlyList<string> ValidatePassword(string? password)
    {
        var errors = new List<string>();

        if (string.IsNullOrEmpty(password))
        {
            errors.Add("Password is required.");
            return errors;
        }

        if (password.Length < PasswordMinLength || password.Length > PasswordMaxLength)
        {
            errors.Add($"Password must be between {PasswordMinLength} and {PasswordMaxLength} characters.");
        }

        if (!password.Any(char.IsLetter))
        {
            errors.Add("Password must contain at least one letter.");
        }

        if (!password.Any(char.IsDigit))
        {
            errors.Add("Password must contain at least one digit.");
        }

        return errors;
    }

    public static bool IsPasswordValid(string? password) => ValidatePassword(password).Count == 0;

    /// <summary>Returns the list of policy violations for a username (empty when valid).</summary>
    public static IReadOnlyList<string> ValidateUsername(string? username)
    {
        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(username))
        {
            errors.Add("Username is required.");
            return errors;
        }

        if (username.Length < UsernameMinLength || username.Length > UsernameMaxLength)
        {
            errors.Add($"Username must be between {UsernameMinLength} and {UsernameMaxLength} characters.");
        }
        else if (!UsernameRegex().IsMatch(username))
        {
            errors.Add("Username may only contain letters, digits, dot, underscore or hyphen.");
        }

        return errors;
    }

    public static bool IsUsernameValid(string? username) => ValidateUsername(username).Count == 0;
}
