using FluentAssertions;
using Sequis.Insurance.Domain.Entities;
using Sequis.Insurance.Domain.Enums;
using Sequis.Insurance.Domain.Exceptions;

namespace Sequis.Insurance.UnitTests.Domain;

/// <summary>
/// Covers the status state machine (Section 3.4) and the invariants enforced by the
/// <see cref="InsuranceApplication"/> aggregate.
/// </summary>
public sealed class ApplicationStatusTransitionTests
{
    private static InsuranceApplication NewApplication() =>
        InsuranceApplication.Create("APP-0001", "Budi Santoso", "LIFE-01", 1200.00m);

    // -----------------------------------------------------------------------------------
    // State machine
    // -----------------------------------------------------------------------------------

    [Theory]
    [InlineData(ApplicationStatus.Submitted, ApplicationStatus.Underwriting)]
    [InlineData(ApplicationStatus.Submitted, ApplicationStatus.Approved)]
    [InlineData(ApplicationStatus.Submitted, ApplicationStatus.Rejected)]
    [InlineData(ApplicationStatus.Underwriting, ApplicationStatus.Approved)]
    [InlineData(ApplicationStatus.Underwriting, ApplicationStatus.Rejected)]
    public void CanTransition_allows_the_documented_forward_moves(
        ApplicationStatus from,
        ApplicationStatus to)
    {
        ApplicationStatusTransitions.CanTransition(from, to).Should().BeTrue();
    }

    [Theory]
    [InlineData(ApplicationStatus.Underwriting, ApplicationStatus.Submitted)]
    [InlineData(ApplicationStatus.Approved, ApplicationStatus.Submitted)]
    [InlineData(ApplicationStatus.Approved, ApplicationStatus.Underwriting)]
    [InlineData(ApplicationStatus.Approved, ApplicationStatus.Rejected)]
    [InlineData(ApplicationStatus.Rejected, ApplicationStatus.Submitted)]
    [InlineData(ApplicationStatus.Rejected, ApplicationStatus.Underwriting)]
    [InlineData(ApplicationStatus.Rejected, ApplicationStatus.Approved)]
    public void CanTransition_rejects_backwards_and_out_of_terminal_moves(
        ApplicationStatus from,
        ApplicationStatus to)
    {
        ApplicationStatusTransitions.CanTransition(from, to).Should().BeFalse();
    }

    [Theory]
    [InlineData(ApplicationStatus.Submitted)]
    [InlineData(ApplicationStatus.Underwriting)]
    [InlineData(ApplicationStatus.Approved)]
    [InlineData(ApplicationStatus.Rejected)]
    public void CanTransition_always_allows_staying_in_the_same_status(ApplicationStatus status)
    {
        ApplicationStatusTransitions.CanTransition(status, status).Should().BeTrue();
    }

    [Fact]
    public void Approved_and_rejected_are_terminal()
    {
        ApplicationStatusTransitions.IsTerminal(ApplicationStatus.Approved).Should().BeTrue();
        ApplicationStatusTransitions.IsTerminal(ApplicationStatus.Rejected).Should().BeTrue();
        ApplicationStatusTransitions.IsTerminal(ApplicationStatus.Submitted).Should().BeFalse();
        ApplicationStatusTransitions.IsTerminal(ApplicationStatus.Underwriting).Should().BeFalse();
    }

    [Fact]
    public void AllowedFrom_lists_the_targets_in_document_order()
    {
        ApplicationStatusTransitions.AllowedFrom(ApplicationStatus.Submitted)
            .Should().Equal(
                ApplicationStatus.Underwriting,
                ApplicationStatus.Approved,
                ApplicationStatus.Rejected);

        ApplicationStatusTransitions.AllowedFrom(ApplicationStatus.Underwriting)
            .Should().Equal(ApplicationStatus.Approved, ApplicationStatus.Rejected);

        ApplicationStatusTransitions.AllowedFrom(ApplicationStatus.Approved).Should().BeEmpty();
    }

    // -----------------------------------------------------------------------------------
    // Status parsing (rejects numeric strings that Enum.TryParse would accept)
    // -----------------------------------------------------------------------------------

    [Theory]
    [InlineData("Submitted", ApplicationStatus.Submitted)]
    [InlineData("Underwriting", ApplicationStatus.Underwriting)]
    [InlineData("Approved", ApplicationStatus.Approved)]
    [InlineData("Rejected", ApplicationStatus.Rejected)]
    [InlineData("submitted", ApplicationStatus.Submitted)]
    [InlineData("UNDERWRITING", ApplicationStatus.Underwriting)]
    [InlineData("  Approved  ", ApplicationStatus.Approved)]
    public void TryParseName_accepts_the_documented_names_case_insensitively(
        string value,
        ApplicationStatus expected)
    {
        ApplicationStatusTransitions.TryParseName(value, out var status).Should().BeTrue();
        status.Should().Be(expected);
    }

    [Theory]
    [InlineData("1")]
    [InlineData("2")]
    [InlineData("99")]
    [InlineData("-1")]
    [InlineData("+2")]
    [InlineData("3.0")]
    [InlineData("Cancelled")]
    [InlineData("Pending")]
    [InlineData("Submitted1")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void TryParseName_rejects_numeric_unknown_and_blank_values(string? value)
    {
        ApplicationStatusTransitions.TryParseName(value, out var status).Should().BeFalse();
        status.Should().Be(default(ApplicationStatus));
    }

    // -----------------------------------------------------------------------------------
    // Aggregate behaviour
    // -----------------------------------------------------------------------------------

    [Fact]
    public void Create_always_starts_in_submitted_regardless_of_input()
    {
        var application = NewApplication();

        application.Status.Should().Be(ApplicationStatus.Submitted);
        application.Id.Should().NotBe(Guid.Empty);
        application.CreatedAt.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromSeconds(5));
        application.UpdatedAt.Should().BeCloseTo(application.CreatedAt, TimeSpan.FromTicks(1));
    }

    [Fact]
    public void Create_trims_the_textual_fields()
    {
        var application = InsuranceApplication.Create("  APP-9  ", "  Siti  ", "  LIFE-02  ", 10m);

        application.ApplicationNumber.Should().Be("APP-9");
        application.CustomerName.Should().Be("Siti");
        application.ProductCode.Should().Be("LIFE-02");
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    public void Create_rejects_a_blank_application_number(string? number)
    {
        var act = () => InsuranceApplication.Create(number!, "Siti", "LIFE-02", 10m);

        act.Should().Throw<BusinessRuleException>().WithMessage("*Application number is required*");
    }

    [Fact]
    public void Create_rejects_a_blank_customer_name()
    {
        var act = () => InsuranceApplication.Create("APP-1", "  ", "LIFE-02", 10m);

        act.Should().Throw<BusinessRuleException>().WithMessage("*Customer name is required*");
    }

    [Fact]
    public void Create_rejects_a_blank_product_code()
    {
        var act = () => InsuranceApplication.Create("APP-1", "Siti", "", 10m);

        act.Should().Throw<BusinessRuleException>().WithMessage("*Product code is required*");
    }

    [Fact]
    public void Create_rejects_an_application_number_over_fifty_characters()
    {
        var number = new string('A', InsuranceApplication.ApplicationNumberMaxLength + 1);

        var act = () => InsuranceApplication.Create(number, "Siti", "LIFE-02", 10m);

        act.Should().Throw<BusinessRuleException>().WithMessage("*must not exceed 50*");
    }

    [Fact]
    public void Create_rejects_a_customer_name_over_two_hundred_characters()
    {
        var name = new string('B', InsuranceApplication.CustomerNameMaxLength + 1);

        var act = () => InsuranceApplication.Create("APP-1", name, "LIFE-02", 10m);

        act.Should().Throw<BusinessRuleException>().WithMessage("*must not exceed 200*");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(-0.01)]
    public void Create_rejects_a_non_positive_premium(decimal premium)
    {
        var act = () => InsuranceApplication.Create("APP-1", "Siti", "LIFE-02", premium);

        act.Should().Throw<BusinessRuleException>().WithMessage("*Premium must be greater than zero*");
    }

    [Fact]
    public void Create_rejects_a_premium_with_more_than_two_decimals()
    {
        var act = () => InsuranceApplication.Create("APP-1", "Siti", "LIFE-02", 10.123m);

        act.Should().Throw<BusinessRuleException>().WithMessage("*at most 2 decimal places*");
    }

    [Fact]
    public void Create_accepts_exactly_two_decimals()
    {
        var application = InsuranceApplication.Create("APP-1", "Siti", "LIFE-02", 10.99m);

        application.Premium.Should().Be(10.99m);
    }

    [Fact]
    public void ChangeStatus_moves_along_a_legal_path()
    {
        var application = NewApplication();

        application.ChangeStatus(ApplicationStatus.Underwriting);
        application.Status.Should().Be(ApplicationStatus.Underwriting);

        application.ChangeStatus(ApplicationStatus.Approved);
        application.Status.Should().Be(ApplicationStatus.Approved);
    }

    [Fact]
    public void ChangeStatus_to_the_same_status_is_a_no_op()
    {
        var application = NewApplication();
        var updatedAt = application.UpdatedAt;

        application.ChangeStatus(ApplicationStatus.Submitted);

        application.Status.Should().Be(ApplicationStatus.Submitted);
        application.UpdatedAt.Should().Be(updatedAt);
    }

    [Fact]
    public void ChangeStatus_throws_for_an_illegal_transition_and_leaves_the_status_untouched()
    {
        var application = NewApplication();
        application.ChangeStatus(ApplicationStatus.Approved);

        var act = () => application.ChangeStatus(ApplicationStatus.Underwriting);

        act.Should().Throw<BusinessRuleException>()
            .WithMessage("*Invalid status transition from 'Approved' to 'Underwriting'*");

        application.Status.Should().Be(ApplicationStatus.Approved);
    }

    [Fact]
    public void UpdateDetails_replaces_the_descriptive_fields()
    {
        var application = NewApplication();

        application.UpdateDetails("APP-2", "Andi", "LIFE-03", 2500.50m);

        application.ApplicationNumber.Should().Be("APP-2");
        application.CustomerName.Should().Be("Andi");
        application.ProductCode.Should().Be("LIFE-03");
        application.Premium.Should().Be(2500.50m);
    }

    [Fact]
    public void UpdateDetails_revalidates_the_invariants()
    {
        var application = NewApplication();

        var act = () => application.UpdateDetails("APP-2", "Andi", "LIFE-03", -5m);

        act.Should().Throw<BusinessRuleException>().WithMessage("*Premium must be greater than zero*");
    }

    [Fact]
    public void Create_sets_the_concurrency_version_to_zero_before_persistence()
    {
        NewApplication().Version.Should().Be(0u);
    }
}
