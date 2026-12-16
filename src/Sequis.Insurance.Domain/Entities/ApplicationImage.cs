using Sequis.Insurance.Domain.Common;
using Sequis.Insurance.Domain.Exceptions;

namespace Sequis.Insurance.Domain.Entities;

/// <summary>
/// An image (supporting document) attached to an insurance application.
/// Binary content is stored in PostgreSQL as <c>BYTEA</c>; metadata is kept in
/// separate columns so that listings never have to read the large binary payload.
/// </summary>
public sealed class ApplicationImage : Entity
{
    public const long MaxFileSizeBytes = 5L * 1024 * 1024;

    // Required by EF Core materialisation.
    private ApplicationImage()
    {
    }

    private ApplicationImage(Guid applicationId, string fileName, string contentType, byte[] data)
    {
        ApplicationId = applicationId;
        FileName = fileName;
        ContentType = contentType;
        FileSize = data.LongLength;
        ImageData = data;
    }

    public Guid ApplicationId { get; private set; }

    public string FileName { get; private set; } = string.Empty;

    public string ContentType { get; private set; } = string.Empty;

    public long FileSize { get; private set; }

    /// <summary>Raw image bytes stored in a <c>BYTEA</c> column.</summary>
    public byte[] ImageData { get; private set; } = Array.Empty<byte>();

    public InsuranceApplication? Application { get; private set; }

    public static ApplicationImage Create(Guid applicationId, string fileName, string contentType, byte[] data)
    {
        if (applicationId == Guid.Empty)
        {
            throw new BusinessRuleException("An image must belong to an application.");
        }

        if (data is null || data.Length == 0)
        {
            throw new BusinessRuleException("Image content is empty.");
        }

        if (data.LongLength > MaxFileSizeBytes)
        {
            throw new BusinessRuleException($"Image exceeds the maximum size of {MaxFileSizeBytes} bytes.");
        }

        var safeName = string.IsNullOrWhiteSpace(fileName) ? "image" : Path.GetFileName(fileName).Trim();
        if (safeName.Length > 255)
        {
            safeName = safeName[^255..];
        }

        return new ApplicationImage(applicationId, safeName, contentType, data);
    }
}
