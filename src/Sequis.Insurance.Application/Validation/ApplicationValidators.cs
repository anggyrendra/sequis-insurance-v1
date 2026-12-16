using FluentValidation;
using Sequis.Insurance.Application.Applications;
using Sequis.Insurance.Domain.Entities;
using Sequis.Insurance.Domain.Enums;

namespace Sequis.Insurance.Application.Validation;

/// <summary>Validates the create payload (Section 3.1).</summary>
public sealed class CreateApplicationRequestValidator : AbstractValidator<CreateApplicationRequest>
{
    public CreateApplicationRequestValidator()
    {
        RuleFor(x => x.ApplicationNumber)
            .NotEmpty().WithMessage("Application number is required.")
            .MaximumLength(InsuranceApplication.ApplicationNumberMaxLength)
            .WithMessage($"Application number must not exceed {InsuranceApplication.ApplicationNumberMaxLength} characters.");

        RuleFor(x => x.CustomerName)
            .NotEmpty().WithMessage("Customer name is required.")
            .MaximumLength(InsuranceApplication.CustomerNameMaxLength)
            .WithMessage($"Customer name must not exceed {InsuranceApplication.CustomerNameMaxLength} characters.");

        RuleFor(x => x.ProductCode)
            .NotEmpty().WithMessage("Product code is required.")
            .MaximumLength(InsuranceApplication.ProductCodeMaxLength)
            .WithMessage($"Product code must not exceed {InsuranceApplication.ProductCodeMaxLength} characters.");

        RuleFor(x => x.Premium)
            .GreaterThan(0m).WithMessage("Premium must be greater than zero.")
            .Must(HaveAtMostTwoDecimals).WithMessage("Premium must have at most 2 decimal places.");
    }

    internal static bool HaveAtMostTwoDecimals(decimal value) =>
        decimal.Round(value, InsuranceApplication.PremiumScale) == value;
}

/// <summary>Validates the update payload, including the optional status value (Section 3.4).</summary>
public sealed class UpdateApplicationRequestValidator : AbstractValidator<UpdateApplicationRequest>
{
    public UpdateApplicationRequestValidator()
    {
        RuleFor(x => x.ApplicationNumber)
            .NotEmpty().WithMessage("Application number is required.")
            .MaximumLength(InsuranceApplication.ApplicationNumberMaxLength)
            .WithMessage($"Application number must not exceed {InsuranceApplication.ApplicationNumberMaxLength} characters.");

        RuleFor(x => x.CustomerName)
            .NotEmpty().WithMessage("Customer name is required.")
            .MaximumLength(InsuranceApplication.CustomerNameMaxLength)
            .WithMessage($"Customer name must not exceed {InsuranceApplication.CustomerNameMaxLength} characters.");

        RuleFor(x => x.ProductCode)
            .NotEmpty().WithMessage("Product code is required.")
            .MaximumLength(InsuranceApplication.ProductCodeMaxLength)
            .WithMessage($"Product code must not exceed {InsuranceApplication.ProductCodeMaxLength} characters.");

        RuleFor(x => x.Premium)
            .GreaterThan(0m).WithMessage("Premium must be greater than zero.")
            .Must(CreateApplicationRequestValidator.HaveAtMostTwoDecimals)
            .WithMessage("Premium must have at most 2 decimal places.");

        RuleFor(x => x.Status)
            .Must(BeAKnownStatus)
            .When(x => !string.IsNullOrWhiteSpace(x.Status))
            .WithMessage("Status must be one of: Submitted, Underwriting, Approved, Rejected.");
    }

    private static bool BeAKnownStatus(string? status) =>
        ApplicationStatusTransitions.TryParseName(status, out _);
}
