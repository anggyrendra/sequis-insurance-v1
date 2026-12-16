using Microsoft.Extensions.Logging;
using Sequis.Insurance.Application.Abstractions.Persistence;
using Sequis.Insurance.Application.Abstractions.Security;
using Sequis.Insurance.Application.Common;
using Sequis.Insurance.Domain.Entities;
using Sequis.Insurance.Domain.Exceptions;

namespace Sequis.Insurance.Application.Images;

/// <summary>
/// Stores images for an application. Content is validated by magic bytes (and decoded)
/// before it is written to PostgreSQL as <c>BYTEA</c>; the 5 MB limit is enforced while
/// streaming so an oversized upload is rejected before it is buffered in full.
/// </summary>
public sealed class ImageService : IImageService
{
    private readonly IImageRepository _images;
    private readonly IApplicationRepository _applications;
    private readonly IImageContentValidator _validator;
    private readonly IUnitOfWork _unitOfWork;
    private readonly ILogger<ImageService> _logger;

    public ImageService(
        IImageRepository images,
        IApplicationRepository applications,
        IImageContentValidator validator,
        IUnitOfWork unitOfWork,
        ILogger<ImageService> logger)
    {
        _images = images;
        _applications = applications;
        _validator = validator;
        _unitOfWork = unitOfWork;
        _logger = logger;
    }

    public async Task<ImageMetadataResponse> UploadAsync(
        Guid applicationId,
        string? fileName,
        string? declaredContentType,
        Stream content,
        CancellationToken cancellationToken = default)
    {
        var application = await _applications.GetByIdAsync(applicationId, cancellationToken)
                          ?? throw NotFoundException.For("Insurance application", applicationId);

        var buffer = await ReadWithLimitAsync(content, _validator.MaxFileSizeBytes, cancellationToken);

        await using var validationStream = new MemoryStream(buffer, writable: false);
        var validation = await _validator.ValidateAsync(validationStream, fileName, cancellationToken);

        if (!validation.IsValid)
        {
            throw new ValidationFailedException(
                new Dictionary<string, string[]>
                {
                    ["file"] = new[] { validation.Error ?? "The uploaded file is not a supported image." }
                });
        }

        var image = ApplicationImage.Create(
            application.Id,
            fileName ?? "image",
            validation.DetectedContentType ?? declaredContentType ?? "application/octet-stream",
            buffer);

        await _images.AddAsync(image, cancellationToken);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        _logger.LogInformation(
            "Uploaded image {ImageId} ({FileSize} bytes) for application {ApplicationId}",
            image.Id,
            image.FileSize,
            application.Id);

        return Map(image.Id, image.ApplicationId, image.FileName, image.ContentType, image.FileSize, image.CreatedAt);
    }

    public async Task<ListResponse<ImageMetadataResponse>> GetForApplicationAsync(
        Guid applicationId,
        CancellationToken cancellationToken = default)
    {
        var application = await _applications.GetByIdAsync(applicationId, cancellationToken)
                          ?? throw NotFoundException.For("Insurance application", applicationId);

        var images = await _images.GetByApplicationIdAsync(application.Id, cancellationToken);

        return new ListResponse<ImageMetadataResponse>(
            images.Select(i => Map(i.Id, i.ApplicationId, i.FileName, i.ContentType, i.FileSize, i.CreatedAt)));
    }

    public async Task<ImageContent> GetContentAsync(Guid imageId, CancellationToken cancellationToken = default)
    {
        var image = await _images.GetWithContentAsync(imageId, cancellationToken)
                    ?? throw NotFoundException.For("Image", imageId);

        return new ImageContent
        {
            Data = image.ImageData,
            ContentType = image.ContentType,
            FileName = image.FileName
        };
    }

    public async Task DeleteAsync(Guid imageId, CancellationToken cancellationToken = default)
    {
        var image = await _images.FindForDeleteAsync(imageId, cancellationToken)
                    ?? throw NotFoundException.For("Image", imageId);

        _images.Remove(image);
        await _unitOfWork.SaveChangesAsync(cancellationToken);

        _logger.LogInformation("Deleted image {ImageId}", imageId);
    }

    /// <summary>
    /// Copies the stream into memory, aborting with <see cref="PayloadTooLargeException"/>
    /// as soon as the limit is exceeded (never buffers more than limit + 1 bytes).
    /// </summary>
    private static async Task<byte[]> ReadWithLimitAsync(Stream source, long maxBytes, CancellationToken cancellationToken)
    {
        using var buffer = new MemoryStream();
        var chunk = new byte[81_920];
        long total = 0;

        int read;
        while ((read = await source.ReadAsync(chunk, cancellationToken)) > 0)
        {
            total += read;

            if (total > maxBytes)
            {
                throw new PayloadTooLargeException(
                    $"The uploaded file exceeds the maximum allowed size of {maxBytes / (1024 * 1024)} MB.");
            }

            buffer.Write(chunk, 0, read);
        }

        return buffer.ToArray();
    }

    private static ImageMetadataResponse Map(
        Guid id,
        Guid applicationId,
        string fileName,
        string contentType,
        long fileSize,
        DateTime createdAt) => new()
    {
        Id = id,
        ApplicationId = applicationId,
        FileName = fileName,
        ContentType = contentType,
        FileSize = fileSize,
        CreatedAt = createdAt,
        ContentUrl = $"/api/images/{id}"
    };
}
