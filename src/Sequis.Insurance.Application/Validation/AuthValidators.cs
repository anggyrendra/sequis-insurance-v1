using FluentValidation;
using Sequis.Insurance.Application.Auth;
using Sequis.Insurance.Application.Security;

namespace Sequis.Insurance.Application.Validation;

/// <summary>Enforces the username and password policy from Section 1.1.</summary>
public sealed class RegisterRequestValidator : AbstractValidator<RegisterRequest>
{
    public RegisterRequestValidator()
    {
        RuleFor(x => x.Username)
            .NotEmpty().WithMessage("Username is required.")
            .Must(PasswordPolicy.IsUsernameValid)
            .WithMessage(
                $"Username must be {PasswordPolicy.UsernameMinLength}-{PasswordPolicy.UsernameMaxLength} characters " +
                "and may only contain letters, digits, dot, underscore or hyphen.");

        RuleFor(x => x.Password)
            .NotEmpty().WithMessage("Password is required.")
            .Must(PasswordPolicy.IsPasswordValid)
            .WithMessage(
                $"Password must be {PasswordPolicy.PasswordMinLength}-{PasswordPolicy.PasswordMaxLength} characters " +
                "and contain at least one letter and one digit.");
    }
}

/// <summary>Login requires both fields to be present; content is checked by the service.</summary>
public sealed class LoginRequestValidator : AbstractValidator<LoginRequest>
{
    public LoginRequestValidator()
    {
        RuleFor(x => x.Username)
            .NotEmpty().WithMessage("Username is required.");

        RuleFor(x => x.Password)
            .NotEmpty().WithMessage("Password is required.");
    }
}

/// <summary>Refresh and logout both require a refresh token value.</summary>
public sealed class RefreshTokenRequestValidator : AbstractValidator<RefreshTokenRequest>
{
    public RefreshTokenRequestValidator()
    {
        RuleFor(x => x.RefreshToken)
            .NotEmpty().WithMessage("Refresh token is required.");
    }
}
