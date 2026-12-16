using Sequis.Insurance.Domain.Common;
using Sequis.Insurance.Domain.Enums;
using Sequis.Insurance.Domain.Exceptions;

namespace Sequis.Insurance.Domain.Entities;

/// <summary>
/// Aggregate root for an insurance application. All state changes flow through the
/// methods below so that invariants (positive premium, legal status transitions,
/// immutable creation timestamp) cannot be bypassed by callers.
/// </summary>
public sealed class InsuranceApplication : Entity
{
    public const int ApplicationNumberMaxLength = 50;
    public const int CustomerNameMaxLength = 200;
    public const int ProductCodeMaxLength = 50;
    public const int PremiumPrecision = 18;
    public const int PremiumScale = 2;

    private readonly List<ApplicationImage> _images = new();

    // Required by EF Core materialisation.
    private InsuranceApplication()
    {
    }

    private InsuranceApplication(
        string applicationNumber,
        string customerName,
        string productCode,
        decimal premium)
    {
        ApplicationNumber = applicationNumber;
        CustomerName = customerName;
        ProductCode = productCode;
        Premium = premium;
        Status = ApplicationStatus.Submitted;
    }

    public string ApplicationNumber { get; private set; } = string.Empty;

    public string CustomerName { get; private set; } = string.Empty;

    public string ProductCode { get; private set; } = string.Empty;

    public decimal Premium { get; private set; }

    public ApplicationStatus Status { get; private set; }

    /// <summary>Optimistic concurrency token mapped to PostgreSQL's <c>xmin</c> system column.</summary>
    public uint Version { get; private set; }

    public IReadOnlyCollection<ApplicationImage> Images => _images.AsReadOnly();

    /// <summary>
    /// Creates a new application. The status is always <see cref="ApplicationStatus.Submitted"/>;
    /// clients can never choose an initial status.
    /// </summary>
    public static InsuranceApplication Create(
        string applicationNumber,
        string customerName,
        string productCode,
        decimal premium)
    {
        var application = new InsuranceApplication(
            Normalise(applicationNumber),
            Normalise(customerName),
            Normalise(productCode),
            premium);

        application.Validate();
        return application;
    }

    /// <summary>Updates the mutable descriptive fields of the application.</summary>
    public void UpdateDetails(string applicationNumber, string customerName, string productCode, decimal premium)
    {
        ApplicationNumber = Normalise(applicationNumber);
        CustomerName = Normalise(customerName);
        ProductCode = Normalise(productCode);
        Premium = premium;

        Validate();
        MarkUpdated();
    }

    /// <summary>
    /// Moves the application to <paramref name="target"/> following the state machine.
    /// Re-applying the current status is a no-op.
    /// </summary>
    /// <exception cref="BusinessRuleException">The transition is not permitted.</exception>
    public void ChangeStatus(ApplicationStatus target)
    {
        if (Status == target)
        {
            return;
        }

        if (!ApplicationStatusTransitions.CanTransition(Status, target))
        {
            throw new BusinessRuleException(
                $"Invalid status transition from '{Status}' to '{target}'.");
        }

        Status = target;
        MarkUpdated();
    }

    private void Validate()
    {
        if (string.IsNullOrWhiteSpace(ApplicationNumber))
        {
            throw new BusinessRuleException("Application number is required.");
        }

        if (ApplicationNumber.Length > ApplicationNumberMaxLength)
        {
            throw new BusinessRuleException(
                $"Application number must not exceed {ApplicationNumberMaxLength} characters.");
        }

        if (string.IsNullOrWhiteSpace(CustomerName))
        {
            throw new BusinessRuleException("Customer name is required.");
        }

        if (CustomerName.Length > CustomerNameMaxLength)
        {
            throw new BusinessRuleException(
                $"Customer name must not exceed {CustomerNameMaxLength} characters.");
        }

        if (string.IsNullOrWhiteSpace(ProductCode))
        {
            throw new BusinessRuleException("Product code is required.");
        }

        if (ProductCode.Length > ProductCodeMaxLength)
        {
            throw new BusinessRuleException(
                $"Product code must not exceed {ProductCodeMaxLength} characters.");
        }

        if (Premium <= 0m)
        {
            throw new BusinessRuleException("Premium must be greater than zero.");
        }

        if (decimal.Round(Premium, PremiumScale) != Premium)
        {
            throw new BusinessRuleException($"Premium must have at most {PremiumScale} decimal places.");
        }
    }

    private static string Normalise(string value) => (value ?? string.Empty).Trim();
}
