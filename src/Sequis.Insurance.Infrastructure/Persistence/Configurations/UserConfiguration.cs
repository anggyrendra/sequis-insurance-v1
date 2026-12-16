using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sequis.Insurance.Domain.Entities;

namespace Sequis.Insurance.Infrastructure.Persistence.Configurations;

/// <summary>
/// Maps <see cref="User"/> to <c>users</c>. The unique index is on
/// <c>normalized_username</c> so usernames are unique case-insensitively.
/// </summary>
public sealed class UserConfiguration : IEntityTypeConfiguration<User>
{
    public void Configure(EntityTypeBuilder<User> builder)
    {
        builder.ToTable("users");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();

        builder.Property(x => x.Username)
            .HasColumnName("username")
            .HasMaxLength(User.UsernameMaxLength)
            .IsRequired();

        builder.Property(x => x.NormalizedUsername)
            .HasColumnName("normalized_username")
            .HasMaxLength(User.UsernameMaxLength)
            .IsRequired();

        builder.Property(x => x.PasswordHash)
            .HasColumnName("password_hash")
            .HasMaxLength(512)
            .IsRequired();

        builder.Property(x => x.LastLoginAt)
            .HasColumnName("last_login_at")
            .HasColumnType("timestamptz");

        builder.Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("timestamptz")
            .IsRequired();

        builder.Property(x => x.UpdatedAt)
            .HasColumnName("updated_at")
            .HasColumnType("timestamptz")
            .IsRequired();

        builder.Property(x => x.Roles)
            .HasColumnName("roles")
            .HasColumnType("text[]")
            .IsRequired();

        builder.HasIndex(x => x.NormalizedUsername)
            .IsUnique()
            .HasDatabaseName("ux_users_normalized_username");
    }
}
