using Sequis.Insurance.Application.Common;

namespace Sequis.Insurance.Application.Images;

/// <summary>Application image use cases (Section 4).</summary>
public interface IImageService
{
    /// <summary>
    /// Validates and stores an uploaded image. Throws <c>NotFoundException</c> when the
    /// application does not exist, <c>PayloadTooLargeException</c> above 5 MB and
    /// <c>ValidationFailedException</c> for unsupported content.
    /// </summary>
    Task<ImageMetadataResponse> UploadAsync(
        Guid applicationId,
        string? fileName,
        string? declaredContentType,
        Stream content,
        CancellationToken cancellationToken = default);

    Task<ListResponse<ImageMetadataResponse>> GetForApplicationAsync(
        Guid applicationId,
        CancellationToken cancellationToken = default);

    Task<ImageContent> GetContentAsync(Guid imageId, CancellationToken cancellationToken = default);

    Task DeleteAsync(Guid imageId, CancellationToken cancellationToken = default);
}
