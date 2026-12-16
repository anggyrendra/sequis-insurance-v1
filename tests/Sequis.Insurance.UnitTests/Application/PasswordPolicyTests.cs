using FluentAssertions;
using Sequis.Insurance.Application.Security;

namespace Sequis.Insurance.UnitTests.Application;

/// <summary>
/// Covers the username and password rules from Section 1.1. These helpers are the single
/// source of truth shared by the validators, so the tests protect both.
/// </summary>
public sealed class PasswordPolicyTests
{
    // -----------------------------------------------------------------------------------
    // Password
    // -----------------------------------------------------------------------------------

    [Theory]
    [InlineData("Passw0rd!123")]
    [InlineData("abcdefg1")]
    [InlineData("1abcdefg")]
    [InlineData("A1bcdefghijklmnop")]
    public void Accepts_passwords_that_satisfy_every_rule(string password)
    {
        PasswordPolicy.IsPasswordValid(password).Should().BeTrue();
        PasswordPolicy.ValidatePassword(password).Should().BeEmpty();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public void Rejects_a_missing_password(string? password)
    {
        PasswordPolicy.ValidatePassword(password)
            .Should().ContainSingle().Which.Should().Be("Password is required.");
    }

    [Fact]
    public void Rejects_a_password_shorter_than_eight_characters()
    {
        var errors = PasswordPolicy.ValidatePassword("Abc1234");

        errors.Should().Contain("Password must be between 8 and 128 characters.");
    }

    [Fact]
    public void Rejects_a_password_longer_than_one_hundred_and_twenty_eight_characters()
    {
        var password = "a1" + new string('x', 127);

        PasswordPolicy.ValidatePassword(password)
            .Should().Contain("Password must be between 8 and 128 characters.");
    }

    [Fact]
    public void Accepts_the_boundary_lengths()
    {
        PasswordPolicy.IsPasswordValid("abcdefg1").Should().BeTrue();
        PasswordPolicy.IsPasswordValid("a1" + new string('x', 126)).Should().BeTrue();
    }

    [Theory]
    [InlineData("12345678")]
    [InlineData("!@#$%^&*()")]
    public void Rejects_a_password_without_a_letter(string password)
    {
        PasswordPolicy.ValidatePassword(password)
            .Should().Contain("Password must contain at least one letter.");
    }

    [Theory]
    [InlineData("abcdefgh")]
    [InlineData("!@#$%^&*()abc")]
    public void Rejects_a_password_without_a_digit(string password)
    {
        PasswordPolicy.ValidatePassword(password)
            .Should().Contain("Password must contain at least one digit.");
    }

    [Fact]
    public void Reports_every_violation_at_once()
    {
        var errors = PasswordPolicy.ValidatePassword("abc");

        errors.Should().HaveCount(2);
        errors.Should().Contain("Password must be between 8 and 128 characters.");
        errors.Should().Contain("Password must contain at least one digit.");
    }

    // -----------------------------------------------------------------------------------
    // Username
    // -----------------------------------------------------------------------------------

    [Theory]
    [InlineData("abc")]
    [InlineData("reviewer")]
    [InlineData("john.doe")]
    [InlineData("john_doe")]
    [InlineData("john-doe")]
    [InlineData("User123")]
    [InlineData("a.b_c-d")]
    public void Accepts_usernames_that_match_the_pattern(string username)
    {
        PasswordPolicy.IsUsernameValid(username).Should().BeTrue();
        PasswordPolicy.ValidateUsername(username).Should().BeEmpty();
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Rejects_a_missing_username(string? username)
    {
        PasswordPolicy.ValidateUsername(username)
            .Should().ContainSingle().Which.Should().Be("Username is required.");
    }

    [Fact]
    public void Rejects_a_username_shorter_than_three_characters()
    {
        PasswordPolicy.ValidateUsername("ab")
            .Should().Contain("Username must be between 3 and 50 characters.");
    }

    [Fact]
    public void Rejects_a_username_longer_than_fifty_characters()
    {
        PasswordPolicy.ValidateUsername(new string('a', 51))
            .Should().Contain("Username must be between 3 and 50 characters.");
    }

    [Fact]
    public void Accepts_username_boundary_lengths()
    {
        PasswordPolicy.IsUsernameValid("abc").Should().BeTrue();
        PasswordPolicy.IsUsernameValid(new string('a', 50)).Should().BeTrue();
    }

    [Theory]
    [InlineData("john doe")]
    [InlineData("john@doe")]
    [InlineData("john/doe")]
    [InlineData("john+doe")]
    [InlineData("john$doe")]
    [InlineData("jöhn")]
    public void Rejects_usernames_with_disallowed_characters(string username)
    {
        PasswordPolicy.ValidateUsername(username)
            .Should().Contain("Username may only contain letters, digits, dot, underscore or hyphen.");
    }
}
