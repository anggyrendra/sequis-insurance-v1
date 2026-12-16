namespace Sequis.Insurance.Application.Images;

/// <summary>Metadata for an uploaded image. The binary payload is never included in listings.</summary>
public sealed class ImageMetadataResponse
{
    public Guid Id { get; init; }

    public Guid ApplicationId { get; init; }

    public string FileName { get; init; } = string.Empty;

    public string ContentType { get; init; } = string.Empty;

    public long FileSize { get; init; }

    public DateTime CreatedAt { get; init; }

    /// <summary>Relative URL that streams the original image content.</summary>
    public string ContentUrl { get; init; } = string.Empty;
}

/// <summary>Lightweight projection used by the repository so listings never load BYTEA data.</summary>
public sealed record ImageMetadata(
    Guid Id,
    Guid ApplicationId,
    string FileName,
    string ContentType,
    long FileSize,
    DateTime CreatedAt);

/// <summary>Result of a successful upload.</summary>
public sealed class UploadImageResult
{
    public ImageMetadataResponse Image { get; init; } = new();
}

/// <summary>Binary content returned by <c>GET /api/images/{imageId}</c>.</summary>
public sealed class ImageContent
{
    public byte[] Data { get; init; } = Array.Empty<byte>();

    public string ContentType { get; init; } = "application/octet-stream";

    public string FileName { get; init; } = string.Empty;
}

/// <summary>Result of validating an uploaded file.</summary>
public sealed record ImageValidationResult(bool IsValid, string? DetectedContentType, string? Error)
{
    public static ImageValidationResult Valid(string contentType) => new(true, contentType, null);

    public static ImageValidationResult Invalid(string error) => new(false, null, error);
}
