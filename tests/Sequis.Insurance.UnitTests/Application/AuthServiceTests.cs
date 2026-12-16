using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using Sequis.Insurance.Application.Abstractions.Persistence;
using Sequis.Insurance.Application.Abstractions.Security;
using Sequis.Insurance.Application.Auth;
using Sequis.Insurance.Application.Options;
using Sequis.Insurance.Domain.Entities;
using Sequis.Insurance.Domain.Exceptions;

namespace Sequis.Insurance.UnitTests.Application;

/// <summary>
/// Behavioural tests for <see cref="AuthService"/> (Section 1). Every collaborator is a strict
/// mock, so an unexpected call (for example saving when nothing changed) fails the test.
/// </summary>
public sealed class AuthServiceTests
{
    private static readonly DateTime Now = new(2026, 2, 1, 8, 0, 0, DateTimeKind.Utc);
    private static readonly Guid UserId = Guid.Parse("22222222-2222-2222-2222-222222222222");

    private sealed class Fixture
    {
        public Mock<IUserRepository> Users { get; } = new(MockBehavior.Strict);
        public Mock<IRefreshTokenRepository> RefreshTokens { get; } = new(MockBehavior.Strict);
        public Mock<IPasswordHasher> PasswordHasher { get; } = new(MockBehavior.Strict);
        public Mock<ITokenHasher> TokenHasher { get; } = new(MockBehavior.Strict);
        public Mock<IJwtTokenService> Jwt { get; } = new(MockBehavior.Strict);
        public Mock<IUnitOfWork> UnitOfWork { get; } = new(MockBehavior.Strict);
        public Mock<IDateTimeProvider> Clock { get; } = new(MockBehavior.Strict);

        public Fixture()
        {
            Clock.SetupGet(c => c.UtcNow).Returns(Now);
        }

        public AuthService CreateService() => new(
            Users.Object,
            RefreshTokens.Object,
            PasswordHasher.Object,
            TokenHasher.Object,
            Jwt.Object,
            UnitOfWork.Object,
            Clock.Object,
            new JwtOptions { AccessTokenMinutes = 15 },
            new RefreshTokenOptions { LifetimeDays = 7 },
            NullLogger<AuthService>.Instance);

        public void SetupTokenIssuing()
        {
            TokenHasher.Setup(t => t.GenerateRawToken()).Returns("raw-refresh-token");
            TokenHasher.Setup(t => t.Hash("raw-refresh-token")).Returns("hashed-refresh-token");
            Jwt.Setup(j => j.CreateAccessToken(It.IsAny<User>()))
                .Returns(new AccessToken("access-token", Now.AddMinutes(15)));
            RefreshTokens
                .Setup(r => r.AddAsync(It.IsAny<RefreshToken>(), It.IsAny<CancellationToken>()))
                .Returns(Task.CompletedTask);
            UnitOfWork.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);
        }
    }

    private static User ExistingUser(string passwordHash = "stored-hash") =>
        User.Create("reviewer", passwordHash, new[] { User.UserRole, User.DashboardViewerRole });

    // -----------------------------------------------------------------------------------
    // Register
    // -----------------------------------------------------------------------------------

    [Fact]
    public async Task Register_creates_the_user_with_the_User_role()
    {
        var f = new Fixture();
        f.Users.Setup(u => u.UsernameExistsAsync("newuser", It.IsAny<CancellationToken>())).ReturnsAsync(false);
        f.PasswordHasher.Setup(p => p.Hash("Passw0rd!123")).Returns("new-hash");
        f.Users.Setup(u => u.AddAsync(It.IsAny<User>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        f.UnitOfWork.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var response = await f.CreateService().RegisterAsync(
            new RegisterRequest { Username = "newuser", Password = "Passw0rd!123" });

        response.Username.Should().Be("newuser");
        response.Roles.Should().Equal(User.UserRole);
        response.Id.Should().NotBe(Guid.Empty);

        f.Users.Verify(
            u => u.AddAsync(
                It.Is<User>(x => x.Username == "newuser" && x.PasswordHash == "new-hash"),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task Register_trims_the_username_before_checking_uniqueness()
    {
        var f = new Fixture();
        f.Users.Setup(u => u.UsernameExistsAsync("trimmed", It.IsAny<CancellationToken>())).ReturnsAsync(false);
        f.PasswordHasher.Setup(p => p.Hash(It.IsAny<string>())).Returns("hash");
        f.Users.Setup(u => u.AddAsync(It.IsAny<User>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        f.UnitOfWork.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var response = await f.CreateService().RegisterAsync(
            new RegisterRequest { Username = "  trimmed  ", Password = "Passw0rd!123" });

        response.Username.Should().Be("trimmed");
    }

    [Fact]
    public async Task Register_throws_a_conflict_when_the_username_is_taken()
    {
        var f = new Fixture();
        f.Users.Setup(u => u.UsernameExistsAsync("reviewer", It.IsAny<CancellationToken>())).ReturnsAsync(true);

        var act = () => f.CreateService().RegisterAsync(
            new RegisterRequest { Username = "reviewer", Password = "Passw0rd!123" });

        await act.Should().ThrowAsync<ConflictException>().WithMessage("*already taken*");
        f.Users.Verify(u => u.AddAsync(It.IsAny<User>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Register_never_returns_tokens()
    {
        var f = new Fixture();
        f.Users.Setup(u => u.UsernameExistsAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(false);
        f.PasswordHasher.Setup(p => p.Hash(It.IsAny<string>())).Returns("hash");
        f.Users.Setup(u => u.AddAsync(It.IsAny<User>(), It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);
        f.UnitOfWork.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var response = await f.CreateService().RegisterAsync(
            new RegisterRequest { Username = "someone", Password = "Passw0rd!123" });

        response.Should().BeOfType<UserResponse>();
        f.Jwt.Verify(j => j.CreateAccessToken(It.IsAny<User>()), Times.Never);
        f.RefreshTokens.Verify(
            r => r.AddAsync(It.IsAny<RefreshToken>(), It.IsAny<CancellationToken>()),
            Times.Never);
    }

    // -----------------------------------------------------------------------------------
    // Login
    // -----------------------------------------------------------------------------------

    [Fact]
    public async Task Login_issues_a_token_pair_for_valid_credentials()
    {
        var f = new Fixture();
        var user = ExistingUser();
        f.Users.Setup(u => u.GetByUsernameAsync("reviewer", It.IsAny<CancellationToken>())).ReturnsAsync(user);
        f.PasswordHasher.Setup(p => p.Verify("Passw0rd!123", "stored-hash")).Returns(true);
        f.SetupTokenIssuing();

        var response = await f.CreateService().LoginAsync(
            new LoginRequest { Username = "reviewer", Password = "Passw0rd!123" });

        response.AccessToken.Should().Be("access-token");
        response.RefreshToken.Should().Be("raw-refresh-token");
        response.TokenType.Should().Be("Bearer");
        response.ExpiresAt.Should().Be(Now.AddMinutes(15));
        response.ExpiresIn.Should().Be(900);
    }

    [Fact]
    public async Task Login_rounds_expiresIn_so_a_15_minute_token_reports_900_seconds()
    {
        // In production the clock is read once inside the token service and again when the
        // response is built, a few hundred microseconds later. The remaining lifetime is then
        // 899.99... seconds, and a truncating cast would advertise 899. Rounding must keep it
        // at the full 900 so clients do not refresh a second early.
        var f = new Fixture();
        var user = ExistingUser();
        var tokenIssued = false;

        f.Users.Setup(u => u.GetByUsernameAsync("reviewer", It.IsAny<CancellationToken>())).ReturnsAsync(user);
        f.PasswordHasher.Setup(p => p.Verify("Passw0rd!123", "stored-hash")).Returns(true);
        f.SetupTokenIssuing();

        f.Clock.SetupGet(c => c.UtcNow).Returns(() => tokenIssued ? Now.AddMilliseconds(20) : Now);
        f.Jwt.Setup(j => j.CreateAccessToken(It.IsAny<User>()))
            .Callback(() => tokenIssued = true)
            .Returns(new AccessToken("access-token", Now.AddMinutes(15)));

        var response = await f.CreateService().LoginAsync(
            new LoginRequest { Username = "reviewer", Password = "Passw0rd!123" });

        response.ExpiresIn.Should().Be(900);
        response.RefreshTokenExpiresAt.Should().Be(Now.AddDays(7));
    }

    [Fact]
    public async Task Login_persists_only_the_hash_of_the_refresh_token()
    {
        var f = new Fixture();
        f.Users.Setup(u => u.GetByUsernameAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ExistingUser());
        f.PasswordHasher.Setup(p => p.Verify(It.IsAny<string>(), It.IsAny<string>())).Returns(true);
        f.SetupTokenIssuing();

        await f.CreateService().LoginAsync(
            new LoginRequest { Username = "reviewer", Password = "Passw0rd!123" });

        f.RefreshTokens.Verify(
            r => r.AddAsync(
                It.Is<RefreshToken>(t => t.TokenHash == "hashed-refresh-token" && t.UserId != Guid.Empty),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task Login_records_the_successful_login_timestamp()
    {
        var f = new Fixture();
        var user = ExistingUser();
        f.Users.Setup(u => u.GetByUsernameAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(user);
        f.PasswordHasher.Setup(p => p.Verify(It.IsAny<string>(), It.IsAny<string>())).Returns(true);
        f.SetupTokenIssuing();

        await f.CreateService().LoginAsync(
            new LoginRequest { Username = "reviewer", Password = "Passw0rd!123" });

        user.LastLoginAt.Should().NotBeNull();
    }

    [Fact]
    public async Task Login_rejects_an_unknown_user_with_the_generic_message()
    {
        var f = new Fixture();
        f.Users.Setup(u => u.GetByUsernameAsync("ghost", It.IsAny<CancellationToken>())).ReturnsAsync((User?)null);
        f.PasswordHasher.Setup(p => p.Verify(It.IsAny<string>(), string.Empty)).Returns(false);

        var act = () => f.CreateService().LoginAsync(
            new LoginRequest { Username = "ghost", Password = "Passw0rd!123" });

        var exception = await act.Should().ThrowAsync<UnauthorizedException>();
        exception.Which.Message.Should().Be("Invalid username or password.");
    }

    [Fact]
    public async Task Login_rejects_a_wrong_password_with_the_same_message_as_an_unknown_user()
    {
        var f = new Fixture();
        f.Users.Setup(u => u.GetByUsernameAsync("reviewer", It.IsAny<CancellationToken>()))
            .ReturnsAsync(ExistingUser());
        f.PasswordHasher.Setup(p => p.Verify(It.IsAny<string>(), It.IsAny<string>())).Returns(false);

        var act = () => f.CreateService().LoginAsync(
            new LoginRequest { Username = "reviewer", Password = "WrongPass1" });

        var exception = await act.Should().ThrowAsync<UnauthorizedException>();
        exception.Which.Message.Should().Be(UnauthorizedException.InvalidCredentialsMessage);
    }

    [Fact]
    public async Task Login_always_runs_the_hasher_even_when_the_user_does_not_exist()
    {
        var f = new Fixture();
        f.Users.Setup(u => u.GetByUsernameAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((User?)null);
        f.PasswordHasher.Setup(p => p.Verify(It.IsAny<string>(), It.IsAny<string>())).Returns(false);

        var act = () => f.CreateService().LoginAsync(
            new LoginRequest { Username = "ghost", Password = "Passw0rd!123" });

        await act.Should().ThrowAsync<UnauthorizedException>();

        f.PasswordHasher.Verify(
            p => p.Verify("Passw0rd!123", It.IsAny<string>()),
            Times.Once);
    }

    [Fact]
    public async Task Login_issues_no_tokens_when_credentials_are_rejected()
    {
        var f = new Fixture();
        f.Users.Setup(u => u.GetByUsernameAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ExistingUser());
        f.PasswordHasher.Setup(p => p.Verify(It.IsAny<string>(), It.IsAny<string>())).Returns(false);

        var act = () => f.CreateService().LoginAsync(
            new LoginRequest { Username = "reviewer", Password = "WrongPass1" });

        await act.Should().ThrowAsync<UnauthorizedException>();

        f.Jwt.Verify(j => j.CreateAccessToken(It.IsAny<User>()), Times.Never);
        f.RefreshTokens.Verify(
            r => r.AddAsync(It.IsAny<RefreshToken>(), It.IsAny<CancellationToken>()),
            Times.Never);
        f.UnitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    // -----------------------------------------------------------------------------------
    // Refresh
    // -----------------------------------------------------------------------------------

    private static RefreshToken StoredToken(DateTime? expiresAt = null, bool revoked = false)
    {
        var token = RefreshToken.Issue(UserId, "hashed-refresh-token", expiresAt ?? Now.AddDays(7));

        if (revoked)
        {
            token.Revoke(Now.AddMinutes(-1), "older-hash");
        }

        return token;
    }

    [Fact]
    public async Task Refresh_rotates_the_token_and_returns_a_new_pair()
    {
        var f = new Fixture();
        var stored = StoredToken();
        f.TokenHasher.Setup(t => t.Hash("old-raw")).Returns("hashed-refresh-token");
        f.RefreshTokens.Setup(r => r.GetByHashAsync("hashed-refresh-token", It.IsAny<CancellationToken>()))
            .ReturnsAsync(stored);
        f.Users.Setup(u => u.GetByIdAsync(UserId, It.IsAny<CancellationToken>())).ReturnsAsync(ExistingUser());
        f.SetupTokenIssuing();

        var response = await f.CreateService().RefreshAsync(
            new RefreshTokenRequest { RefreshToken = "old-raw" });

        response.RefreshToken.Should().Be("raw-refresh-token");
        response.AccessToken.Should().Be("access-token");
        stored.IsRevoked.Should().BeTrue();
        stored.ReplacedByTokenHash.Should().Be("hashed-refresh-token");
    }

    [Fact]
    public async Task Refresh_persists_the_new_token_with_a_seven_day_lifetime()
    {
        var f = new Fixture();
        f.TokenHasher.Setup(t => t.Hash("old-raw")).Returns("hashed-refresh-token");
        f.RefreshTokens.Setup(r => r.GetByHashAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(StoredToken());
        f.Users.Setup(u => u.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(ExistingUser());
        f.SetupTokenIssuing();

        await f.CreateService().RefreshAsync(new RefreshTokenRequest { RefreshToken = "old-raw" });

        f.RefreshTokens.Verify(
            r => r.AddAsync(
                It.Is<RefreshToken>(t => t.ExpiresAt == Now.AddDays(7)),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task Refresh_rejects_an_unknown_token()
    {
        var f = new Fixture();
        f.TokenHasher.Setup(t => t.Hash(It.IsAny<string>())).Returns("unknown-hash");
        f.RefreshTokens.Setup(r => r.GetByHashAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((RefreshToken?)null);

        var act = () => f.CreateService().RefreshAsync(
            new RefreshTokenRequest { RefreshToken = "nope" });

        var exception = await act.Should().ThrowAsync<UnauthorizedException>();
        exception.Which.Message.Should().Be(UnauthorizedException.InvalidRefreshTokenMessage);
    }

    [Fact]
    public async Task Refresh_rejects_an_expired_token()
    {
        var f = new Fixture();
        f.TokenHasher.Setup(t => t.Hash(It.IsAny<string>())).Returns("hashed-refresh-token");
        f.RefreshTokens.Setup(r => r.GetByHashAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(StoredToken(expiresAt: Now.AddMinutes(-1)));

        var act = () => f.CreateService().RefreshAsync(
            new RefreshTokenRequest { RefreshToken = "old-raw" });

        await act.Should().ThrowAsync<UnauthorizedException>()
            .WithMessage(UnauthorizedException.InvalidRefreshTokenMessage);
    }

    [Fact]
    public async Task Refresh_revokes_every_token_for_the_user_when_a_rotated_token_is_replayed()
    {
        var f = new Fixture();
        f.TokenHasher.Setup(t => t.Hash(It.IsAny<string>())).Returns("hashed-refresh-token");
        f.RefreshTokens.Setup(r => r.GetByHashAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(StoredToken(revoked: true));
        f.RefreshTokens
            .Setup(r => r.RevokeAllForUserAsync(UserId, Now, It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        f.UnitOfWork.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var act = () => f.CreateService().RefreshAsync(
            new RefreshTokenRequest { RefreshToken = "replayed" });

        await act.Should().ThrowAsync<UnauthorizedException>()
            .WithMessage(UnauthorizedException.InvalidRefreshTokenMessage);

        f.RefreshTokens.Verify(
            r => r.RevokeAllForUserAsync(UserId, Now, It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task Refresh_issues_no_new_tokens_when_a_replay_is_detected()
    {
        var f = new Fixture();
        f.TokenHasher.Setup(t => t.Hash(It.IsAny<string>())).Returns("hashed-refresh-token");
        f.RefreshTokens.Setup(r => r.GetByHashAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(StoredToken(revoked: true));
        f.RefreshTokens
            .Setup(r => r.RevokeAllForUserAsync(It.IsAny<Guid>(), It.IsAny<DateTime>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        f.UnitOfWork.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        var act = () => f.CreateService().RefreshAsync(
            new RefreshTokenRequest { RefreshToken = "replayed" });

        await act.Should().ThrowAsync<UnauthorizedException>();

        f.Jwt.Verify(j => j.CreateAccessToken(It.IsAny<User>()), Times.Never);
    }

    [Fact]
    public async Task Refresh_rejects_a_token_whose_user_no_longer_exists()
    {
        var f = new Fixture();
        f.TokenHasher.Setup(t => t.Hash(It.IsAny<string>())).Returns("hashed-refresh-token");
        f.RefreshTokens.Setup(r => r.GetByHashAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(StoredToken());
        f.Users.Setup(u => u.GetByIdAsync(It.IsAny<Guid>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((User?)null);

        var act = () => f.CreateService().RefreshAsync(
            new RefreshTokenRequest { RefreshToken = "old-raw" });

        await act.Should().ThrowAsync<UnauthorizedException>()
            .WithMessage(UnauthorizedException.InvalidRefreshTokenMessage);
    }

    // -----------------------------------------------------------------------------------
    // Logout
    // -----------------------------------------------------------------------------------

    [Fact]
    public async Task Logout_revokes_the_supplied_token()
    {
        var f = new Fixture();
        var stored = StoredToken();
        f.TokenHasher.Setup(t => t.Hash("raw")).Returns("hashed-refresh-token");
        f.RefreshTokens.Setup(r => r.GetByHashAsync("hashed-refresh-token", It.IsAny<CancellationToken>()))
            .ReturnsAsync(stored);
        f.UnitOfWork.Setup(u => u.SaveChangesAsync(It.IsAny<CancellationToken>())).ReturnsAsync(1);

        await f.CreateService().LogoutAsync(new RefreshTokenRequest { RefreshToken = "raw" });

        stored.IsRevoked.Should().BeTrue();
        stored.RevokedAt.Should().Be(Now);
    }

    [Fact]
    public async Task Logout_is_silent_for_an_unknown_token()
    {
        var f = new Fixture();
        f.TokenHasher.Setup(t => t.Hash(It.IsAny<string>())).Returns("unknown");
        f.RefreshTokens.Setup(r => r.GetByHashAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((RefreshToken?)null);

        await f.CreateService().LogoutAsync(new RefreshTokenRequest { RefreshToken = "raw" });

        f.UnitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task Logout_is_idempotent_for_an_already_revoked_token()
    {
        var f = new Fixture();
        var stored = StoredToken(revoked: true);
        var revokedAt = stored.RevokedAt;

        f.TokenHasher.Setup(t => t.Hash(It.IsAny<string>())).Returns("hashed-refresh-token");
        f.RefreshTokens.Setup(r => r.GetByHashAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(stored);

        await f.CreateService().LogoutAsync(new RefreshTokenRequest { RefreshToken = "raw" });

        stored.RevokedAt.Should().Be(revokedAt);
        f.UnitOfWork.Verify(u => u.SaveChangesAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Logout_with_a_blank_token_does_nothing(string? token)
    {
        var f = new Fixture();

        await f.CreateService().LogoutAsync(new RefreshTokenRequest { RefreshToken = token });

        f.TokenHasher.Verify(t => t.Hash(It.IsAny<string>()), Times.Never);
    }
}
