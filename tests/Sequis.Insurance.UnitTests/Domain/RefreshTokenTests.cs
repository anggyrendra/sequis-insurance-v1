using FluentAssertions;
using Sequis.Insurance.Domain.Entities;

namespace Sequis.Insurance.UnitTests.Domain;

/// <summary>
/// Covers the refresh-token lifecycle: expiry, revocation and the rotation audit trail
/// (Section 1.4).
/// </summary>
public sealed class RefreshTokenTests
{
    private static readonly DateTime Now = new(2026, 2, 1, 8, 0, 0, DateTimeKind.Utc);
    private static readonly Guid UserId = Guid.Parse("11111111-1111-1111-1111-111111111111");

    private static RefreshToken Issue(TimeSpan? lifetime = null) =>
        RefreshToken.Issue(UserId, "hash-1", Now.Add(lifetime ?? TimeSpan.FromDays(7)));

    [Fact]
    public void Issue_copies_the_supplied_values()
    {
        var token = Issue();

        token.UserId.Should().Be(UserId);
        token.TokenHash.Should().Be("hash-1");
        token.ExpiresAt.Should().Be(Now.AddDays(7));
        token.RevokedAt.Should().BeNull();
        token.ReplacedByTokenHash.Should().BeNull();
    }

    [Fact]
    public void Issue_generates_a_non_empty_identifier()
    {
        Issue().Id.Should().NotBe(Guid.Empty);
    }

    [Fact]
    public void A_freshly_issued_token_is_active()
    {
        Issue().IsActive(Now).Should().BeTrue();
    }

    [Fact]
    public void A_token_is_still_active_one_tick_before_expiry()
    {
        var token = Issue(TimeSpan.FromMinutes(5));

        token.IsExpired(Now.AddMinutes(5).AddTicks(-1)).Should().BeFalse();
        token.IsActive(Now.AddMinutes(5).AddTicks(-1)).Should().BeTrue();
    }

    [Fact]
    public void A_token_is_expired_exactly_at_its_expiry_instant()
    {
        var token = Issue(TimeSpan.FromMinutes(5));

        token.IsExpired(Now.AddMinutes(5)).Should().BeTrue();
        token.IsActive(Now.AddMinutes(5)).Should().BeFalse();
    }

    [Fact]
    public void A_token_is_expired_after_its_expiry_instant()
    {
        var token = Issue(TimeSpan.FromMinutes(5));

        token.IsExpired(Now.AddDays(1)).Should().BeTrue();
    }

    [Fact]
    public void Revoke_marks_the_token_and_records_the_replacement_hash()
    {
        var token = Issue();

        token.Revoke(Now, "hash-2");

        token.IsRevoked.Should().BeTrue();
        token.RevokedAt.Should().Be(Now);
        token.ReplacedByTokenHash.Should().Be("hash-2");
    }

    [Fact]
    public void Revoke_without_a_replacement_leaves_the_audit_field_empty()
    {
        var token = Issue();

        token.Revoke(Now);

        token.IsRevoked.Should().BeTrue();
        token.ReplacedByTokenHash.Should().BeNull();
    }

    [Fact]
    public void Revoke_is_idempotent_and_keeps_the_first_timestamp()
    {
        var token = Issue();

        token.Revoke(Now, "hash-2");
        token.Revoke(Now.AddHours(1), "hash-3");

        token.RevokedAt.Should().Be(Now);
        token.ReplacedByTokenHash.Should().Be("hash-2");
    }

    [Fact]
    public void A_revoked_token_is_never_active_even_before_its_expiry()
    {
        var token = Issue();
        token.Revoke(Now);

        token.IsActive(Now).Should().BeFalse();
        token.IsActive(Now.AddMinutes(1)).Should().BeFalse();
    }

    [Fact]
    public void An_expired_token_is_not_reported_as_revoked()
    {
        var token = Issue(TimeSpan.FromMinutes(1));

        token.IsRevoked.Should().BeFalse();
        token.IsExpired(Now.AddMinutes(2)).Should().BeTrue();
    }

    [Fact]
    public void Two_tokens_are_independent()
    {
        var first = Issue();
        var second = RefreshToken.Issue(UserId, "hash-2", Now.AddDays(7));

        first.Revoke(Now);

        first.IsRevoked.Should().BeTrue();
        second.IsRevoked.Should().BeFalse();
        second.Id.Should().NotBe(first.Id);
    }
}
