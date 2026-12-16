using Microsoft.EntityFrameworkCore;
using Sequis.Insurance.Application.Abstractions.Persistence;
using Sequis.Insurance.Application.Images;
using Sequis.Insurance.Domain.Entities;

namespace Sequis.Insurance.Infrastructure.Persistence.Repositories;

/// <summary>
/// EF Core implementation of <see cref="IImageRepository"/>.
/// Listings project to <see cref="ImageMetadata"/> so the <c>bytea</c> column is not
/// transferred; only the content endpoint reads the binary payload.
/// </summary>
public sealed class ImageRepository : IImageRepository
{
    private readonly AppDbContext _context;

    public ImageRepository(AppDbContext context) => _context = context;

    public async Task AddAsync(ApplicationImage image, CancellationToken cancellationToken = default) =>
        await _context.ApplicationImages.AddAsync(image, cancellationToken);

    public async Task<ImageMetadata?> GetMetadataAsync(Guid id, CancellationToken cancellationToken = default) =>
        await _context.ApplicationImages
            .AsNoTracking()
            .Where(x => x.Id == id)
            .Select(x => new ImageMetadata(
                x.Id,
                x.ApplicationId,
                x.FileName,
                x.ContentType,
                x.FileSize,
                x.CreatedAt))
            .FirstOrDefaultAsync(cancellationToken);

    public Task<ApplicationImage?> GetWithContentAsync(Guid id, CancellationToken cancellationToken = default) =>
        _context.ApplicationImages.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

    public async Task<IReadOnlyList<ImageMetadata>> GetByApplicationIdAsync(
        Guid applicationId,
        CancellationToken cancellationToken = default) =>
        await _context.ApplicationImages
            .AsNoTracking()
            .Where(x => x.ApplicationId == applicationId)
            .OrderByDescending(x => x.CreatedAt)
            .Select(x => new ImageMetadata(
                x.Id,
                x.ApplicationId,
                x.FileName,
                x.ContentType,
                x.FileSize,
                x.CreatedAt))
            .ToListAsync(cancellationToken);

    public Task<ApplicationImage?> FindForDeleteAsync(Guid id, CancellationToken cancellationToken = default) =>
        _context.ApplicationImages.FirstOrDefaultAsync(x => x.Id == id, cancellationToken);

    public void Remove(ApplicationImage image) => _context.ApplicationImages.Remove(image);
}
