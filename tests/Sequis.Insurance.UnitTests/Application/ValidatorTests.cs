using FluentAssertions;
using FluentValidation.Results;
using Sequis.Insurance.Application.Applications;
using Sequis.Insurance.Application.Auth;
using Sequis.Insurance.Application.Validation;

namespace Sequis.Insurance.UnitTests.Application;

/// <summary>
/// Covers the FluentValidation rules that back the 400 responses for malformed payloads.
/// </summary>
public sealed class ValidatorTests
{
    private static string[] MessagesFor(ValidationResult result, string property) =>
        result.Errors.Where(e => e.PropertyName == property).Select(e => e.ErrorMessage).ToArray();

    // -----------------------------------------------------------------------------------
    // Register
    // -----------------------------------------------------------------------------------

    [Fact]
    public void Register_accepts_a_valid_payload()
    {
        var result = new RegisterRequestValidator()
            .Validate(new RegisterRequest { Username = "reviewer", Password = "Passw0rd!123" });

        result.IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    public void Register_rejects_a_missing_username(string? username)
    {
        var result = new RegisterRequestValidator()
            .Validate(new RegisterRequest { Username = username, Password = "Passw0rd!123" });

        result.IsValid.Should().BeFalse();
        MessagesFor(result, nameof(RegisterRequest.Username)).Should().Contain("Username is required.");
    }

    [Fact]
    public void Register_rejects_a_username_that_violates_the_pattern()
    {
        var result = new RegisterRequestValidator()
            .Validate(new RegisterRequest { Username = "bad user!", Password = "Passw0rd!123" });

        result.IsValid.Should().BeFalse();
        MessagesFor(result, nameof(RegisterRequest.Username))
            .Should().ContainMatch("*3-50 characters*");
    }

    [Theory]
    [InlineData("short1")]
    [InlineData("nodigitshere")]
    [InlineData("12345678")]
    public void Register_rejects_a_password_that_violates_the_policy(string password)
    {
        var result = new RegisterRequestValidator()
            .Validate(new RegisterRequest { Username = "reviewer", Password = password });

        result.IsValid.Should().BeFalse();
        MessagesFor(result, nameof(RegisterRequest.Password))
            .Should().ContainMatch("*8-128 characters*");
    }

    [Fact]
    public void Register_rejects_a_missing_password()
    {
        var result = new RegisterRequestValidator()
            .Validate(new RegisterRequest { Username = "reviewer", Password = null });

        result.IsValid.Should().BeFalse();
        MessagesFor(result, nameof(RegisterRequest.Password)).Should().Contain("Password is required.");
    }

    // -----------------------------------------------------------------------------------
    // Login
    // -----------------------------------------------------------------------------------

    [Fact]
    public void Login_accepts_any_non_empty_credentials()
    {
        var result = new LoginRequestValidator()
            .Validate(new LoginRequest { Username = "reviewer", Password = "x" });

        result.IsValid.Should().BeTrue();
    }

    [Fact]
    public void Login_requires_both_fields()
    {
        var result = new LoginRequestValidator()
            .Validate(new LoginRequest { Username = "", Password = "" });

        result.IsValid.Should().BeFalse();
        result.Errors.Should().HaveCount(2);
    }

    // -----------------------------------------------------------------------------------
    // Refresh / logout
    // -----------------------------------------------------------------------------------

    [Fact]
    public void Refresh_requires_a_token()
    {
        var result = new RefreshTokenRequestValidator()
            .Validate(new RefreshTokenRequest { RefreshToken = "  " });

        result.IsValid.Should().BeFalse();
        MessagesFor(result, nameof(RefreshTokenRequest.RefreshToken))
            .Should().Contain("Refresh token is required.");
    }

    [Fact]
    public void Refresh_accepts_a_token()
    {
        new RefreshTokenRequestValidator()
            .Validate(new RefreshTokenRequest { RefreshToken = "abc" })
            .IsValid.Should().BeTrue();
    }

    // -----------------------------------------------------------------------------------
    // Create application
    // -----------------------------------------------------------------------------------

    private static CreateApplicationRequest ValidCreate() => new()
    {
        ApplicationNumber = "APP-0001",
        CustomerName = "Budi Santoso",
        ProductCode = "LIFE-01",
        Premium = 1200.00m
    };

    [Fact]
    public void Create_accepts_a_valid_payload()
    {
        new CreateApplicationRequestValidator().Validate(ValidCreate()).IsValid.Should().BeTrue();
    }

    [Fact]
    public void Create_rejects_missing_mandatory_fields()
    {
        var result = new CreateApplicationRequestValidator().Validate(new CreateApplicationRequest());

        result.IsValid.Should().BeFalse();
        MessagesFor(result, nameof(CreateApplicationRequest.ApplicationNumber))
            .Should().Contain("Application number is required.");
        MessagesFor(result, nameof(CreateApplicationRequest.CustomerName))
            .Should().Contain("Customer name is required.");
        MessagesFor(result, nameof(CreateApplicationRequest.ProductCode))
            .Should().Contain("Product code is required.");
        MessagesFor(result, nameof(CreateApplicationRequest.Premium))
            .Should().Contain("Premium must be greater than zero.");
    }

    [Fact]
    public void Create_rejects_a_premium_with_three_decimals()
    {
        var request = ValidCreate();
        request.Premium = 10.123m;

        var result = new CreateApplicationRequestValidator().Validate(request);

        result.IsValid.Should().BeFalse();
        MessagesFor(result, nameof(CreateApplicationRequest.Premium))
            .Should().Contain("Premium must have at most 2 decimal places.");
    }

    [Fact]
    public void Create_rejects_over_long_text_fields()
    {
        var request = ValidCreate();
        request.ApplicationNumber = new string('A', 51);
        request.CustomerName = new string('B', 201);
        request.ProductCode = new string('C', 51);

        var result = new CreateApplicationRequestValidator().Validate(request);

        result.IsValid.Should().BeFalse();
        MessagesFor(result, nameof(CreateApplicationRequest.ApplicationNumber))
            .Should().Contain("Application number must not exceed 50 characters.");
        MessagesFor(result, nameof(CreateApplicationRequest.CustomerName))
            .Should().Contain("Customer name must not exceed 200 characters.");
        MessagesFor(result, nameof(CreateApplicationRequest.ProductCode))
            .Should().Contain("Product code must not exceed 50 characters.");
    }

    // -----------------------------------------------------------------------------------
    // Update application
    // -----------------------------------------------------------------------------------

    private static UpdateApplicationRequest ValidUpdate() => new()
    {
        ApplicationNumber = "APP-0001",
        CustomerName = "Budi Santoso",
        ProductCode = "LIFE-01",
        Premium = 1200.00m,
        Status = "Underwriting"
    };

    [Fact]
    public void Update_accepts_a_valid_payload()
    {
        new UpdateApplicationRequestValidator().Validate(ValidUpdate()).IsValid.Should().BeTrue();
    }

    [Fact]
    public void Update_accepts_a_null_status()
    {
        var request = ValidUpdate();
        request.Status = null;

        new UpdateApplicationRequestValidator().Validate(request).IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData("Submitted")]
    [InlineData("underwriting")]
    [InlineData("APPROVED")]
    [InlineData("Rejected")]
    public void Update_accepts_a_known_status_in_any_case(string status)
    {
        var request = ValidUpdate();
        request.Status = status;

        new UpdateApplicationRequestValidator().Validate(request).IsValid.Should().BeTrue();
    }

    [Theory]
    [InlineData("Cancelled")]
    [InlineData("Pending")]
    [InlineData("1")]
    [InlineData("99")]
    public void Update_rejects_an_unknown_status(string status)
    {
        var request = ValidUpdate();
        request.Status = status;

        var result = new UpdateApplicationRequestValidator().Validate(request);

        result.IsValid.Should().BeFalse();
        MessagesFor(result, nameof(UpdateApplicationRequest.Status))
            .Should().Contain("Status must be one of: Submitted, Underwriting, Approved, Rejected.");
    }
}
