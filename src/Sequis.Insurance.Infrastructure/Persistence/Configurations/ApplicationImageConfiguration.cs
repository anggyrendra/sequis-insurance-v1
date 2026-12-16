using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Sequis.Insurance.Domain.Entities;

namespace Sequis.Insurance.Infrastructure.Persistence.Configurations;

/// <summary>
/// Maps <see cref="ApplicationImage"/> to <c>application_images</c>.
/// Binary content is stored in a <c>bytea</c> column; listings project metadata only
/// so the large payload is never read unnecessarily.
/// </summary>
public sealed class ApplicationImageConfiguration : IEntityTypeConfiguration<ApplicationImage>
{
    public void Configure(EntityTypeBuilder<ApplicationImage> builder)
    {
        builder.ToTable("application_images");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .HasColumnName("id")
            .ValueGeneratedNever();

        builder.Property(x => x.ApplicationId)
            .HasColumnName("application_id")
            .IsRequired();

        builder.Property(x => x.FileName)
            .HasColumnName("file_name")
            .HasMaxLength(255)
            .IsRequired();

        builder.Property(x => x.ContentType)
            .HasColumnName("content_type")
            .HasMaxLength(100)
            .IsRequired();

        builder.Property(x => x.FileSize)
            .HasColumnName("file_size")
            .IsRequired();

        builder.Property(x => x.ImageData)
            .HasColumnName("image_data")
            .HasColumnType("bytea")
            .IsRequired();

        builder.Property(x => x.CreatedAt)
            .HasColumnName("created_at")
            .HasColumnType("timestamptz")
            .IsRequired();

        builder.Property(x => x.UpdatedAt)
            .HasColumnName("updated_at")
            .HasColumnType("timestamptz")
            .IsRequired();

        builder.HasIndex(x => new { x.ApplicationId, x.CreatedAt })
            .HasDatabaseName("ix_application_images_application_id_created_at");
    }
}
