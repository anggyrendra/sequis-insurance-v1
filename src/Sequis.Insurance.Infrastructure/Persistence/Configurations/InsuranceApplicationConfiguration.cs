using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sequis.Insurance.Domain.Entities;

namespace Sequis.Insurance.Infrastructure.Persistence.Configurations;

/// <summary>
/// Maps <see cref="InsuranceApplication"/> to <c>insurance_applications</c>.
/// Indexes are chosen to serve the dashboard queries:
/// <list type="bullet">
///   <item>unique index on <c>application_number</c> enforces the business rule in the database;</item>
///   <item>composite index on <c>(status, created_at DESC)</c> covers filtering plus sorting;</item>
///   <item><c>xmin</c> is used as an optimistic concurrency token.</item>
/// </list>
/// </summary>
public sealed class InsuranceApplicationConfiguration : IEntityTypeConfiguration<InsuranceApplication>
{
    public void Configure(EntityTypeBuilder<InsuranceApplication> builder)
    {
        builder.ToTable("insurance_applications");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();

        builder.Property(x => x.ApplicationNumber)
            .HasColumnName("application_number")
            .HasMaxLength(InsuranceApplication.ApplicationNumberMaxLength)
            .IsRequired();

        builder.Property(x => x.CustomerName)
            .HasColumnName("customer_name")
            .HasMaxLength(InsuranceApplication.CustomerNameMaxLength)
            .IsRequired();

        builder.Property(x => x.ProductCode)
            .HasColumnName("product_code")
            .HasMaxLength(InsuranceApplication.ProductCodeMaxLength)
            .IsRequired();

        builder.Property(x => x.Premium)
            .HasColumnName("premium")
            .HasPrecision(InsuranceApplication.PremiumPrecision, InsuranceApplication.PremiumScale)
            .IsRequired();

        builder.Property(x => x.Status)
            .HasColumnName("status")
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsRequired();

        builder.Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("timestamptz")
            .IsRequired();

        builder.Property(x => x.UpdatedAt)
            .HasColumnName("updated_at")
            .HasColumnType("timestamptz")
            .IsRequired();

        builder.HasIndex(x => x.ApplicationNumber)
            .IsUnique()
            .HasDatabaseName("ux_insurance_applications_application_number");

        builder.HasIndex(x => new { x.Status, x.CreatedAt })
            .HasDatabaseName("ix_insurance_applications_status_created_at")
            .IsDescending(false, true);

        builder.HasIndex(x => x.CreatedAt)
            .HasDatabaseName("ix_insurance_applications_created_at")
            .IsDescending(true);

        builder.HasMany(x => x.Images)
            .WithOne(x => x.Application)
            .HasForeignKey(x => x.ApplicationId)
            .OnDelete(DeleteBehavior.Cascade)
            .HasConstraintName("fk_application_images_insurance_applications");

        builder.Navigation(x => x.Images).UsePropertyAccessMode(PropertyAccessMode.Field);

        // PostgreSQL system column used for optimistic concurrency checks. IsRowVersion() maps
        // to the xmin system column on Npgsql and replaces the obsolete UseXminAsConcurrencyToken().
        builder.Property(x => x.Version)
            .HasColumnName("xmin")
            .HasColumnType("xid")
            .ValueGeneratedOnAddOrUpdate()
            .IsConcurrencyToken();
    }
}
