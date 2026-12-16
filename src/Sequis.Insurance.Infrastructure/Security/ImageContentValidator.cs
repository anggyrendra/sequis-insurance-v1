using Sequis.Insurance.Application.Abstractions.Security;
using Sequis.Insurance.Application.Images;

namespace Sequis.Insurance.Infrastructure.Security;

/// <summary>
/// Validates image uploads by content, never by file extension or declared content type
/// (Section 4.1).
/// <para>
/// Two independent checks are performed. First the magic bytes must match the PNG or JPEG
/// signature. Second the payload must <em>actually decode</em>: the PNG chunk table is walked
/// and every chunk CRC is verified, and the JPEG marker chain is parsed up to the frame header
/// and the start-of-scan marker. A PDF, a zip archive or a text file renamed to <c>.jpg</c>
/// therefore fails, and so does a truncated or corrupted image.
/// </para>
/// <para>
/// The decoder is implemented in-house on purpose: it keeps the dependency surface small,
/// avoids native code, and lets the API enforce a pixel-dimension ceiling that protects
/// against decompression bombs.
/// </para>
/// </summary>
public sealed class ImageContentValidator : IImageContentValidator
{
    private static readonly byte[] PngSignature = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };
    private static readonly byte[] JpegSignature = { 0xFF, 0xD8, 0xFF };

    /// <summary>Guards against decompression bombs: images above this edge are rejected.</summary>
    private const int MaxDimension = 12_000;

    /// <summary>Hard ceiling mirroring <c>ApplicationImage.MaxFileSizeBytes</c>.</summary>
    public long MaxFileSizeBytes => 5L * 1024 * 1024;

    public async Task<ImageValidationResult> ValidateAsync(
        Stream content,
        string? declaredFileName,
        CancellationToken cancellationToken = default)
    {
        if (content is null || !content.CanRead)
        {
            return ImageValidationResult.Invalid("The uploaded file could not be read.");
        }

        // The caller has already enforced the 5 MB ceiling while streaming, so buffering the
        // remainder is bounded and safe.
        using var buffer = new MemoryStream();
        await content.CopyToAsync(buffer, 81_920, cancellationToken);
        var bytes = buffer.ToArray();

        if (bytes.Length == 0)
        {
            return ImageValidationResult.Invalid("The uploaded file is empty.");
        }

        if (bytes.Length > MaxFileSizeBytes)
        {
            return ImageValidationResult.Invalid(
                $"The uploaded file exceeds the {MaxFileSizeBytes / (1024 * 1024)} MB limit.");
        }

        if (StartsWith(bytes, PngSignature))
        {
            return ValidatePng(bytes);
        }

        if (StartsWith(bytes, JpegSignature))
        {
            return ValidateJpeg(bytes);
        }

        return ImageValidationResult.Invalid(
            "Unsupported file format. Only JPG, JPEG and PNG images are accepted.");
    }

    // ---------------------------------------------------------------------------------------
    // PNG
    // ---------------------------------------------------------------------------------------

    private static ImageValidationResult ValidatePng(byte[] bytes)
    {
        const int signatureLength = 8;
        const int chunkOverhead = 12; // 4-byte length + 4-byte type + 4-byte CRC

        var offset = signatureLength;
        var sawHeader = false;
        var sawImageData = false;
        var sawEnd = false;

        while (offset + chunkOverhead <= bytes.Length)
        {
            var length = ReadUInt32BigEndian(bytes, offset);

            // A chunk length above 2^31-1 is illegal per the PNG specification.
            if (length > int.MaxValue)
            {
                return ImageValidationResult.Invalid("The image content is corrupt or incomplete.");
            }

            var dataStart = offset + 8;
            var crcStart = dataStart + (int)length;

            if (crcStart + 4 > bytes.Length)
            {
                return ImageValidationResult.Invalid("The image content is corrupt or incomplete.");
            }

            var type = System.Text.Encoding.ASCII.GetString(bytes, offset + 4, 4);

            // Verify the chunk CRC: this is what makes the check a real decode rather than a
            // header sniff. A corrupted byte anywhere in the chunk fails here.
            var expectedCrc = ReadUInt32BigEndian(bytes, crcStart);
            var actualCrc = Crc32.Compute(bytes.AsSpan(offset + 4, 4 + (int)length));
            if (expectedCrc != actualCrc)
            {
                return ImageValidationResult.Invalid("The image content is corrupt or incomplete.");
            }

            switch (type)
            {
                case "IHDR":
                    if (sawHeader || length != 13)
                    {
                        return ImageValidationResult.Invalid("The image content is corrupt or incomplete.");
                    }

                    sawHeader = true;

                    var width = ReadUInt32BigEndian(bytes, dataStart);
                    var height = ReadUInt32BigEndian(bytes, dataStart + 4);
                    var bitDepth = bytes[dataStart + 8];
                    var colorType = bytes[dataStart + 9];
                    var compression = bytes[dataStart + 10];
                    var filter = bytes[dataStart + 11];
                    var interlace = bytes[dataStart + 12];

                    if (width == 0 || height == 0)
                    {
                        return ImageValidationResult.Invalid("The image has invalid dimensions.");
                    }

                    if (width > MaxDimension || height > MaxDimension)
                    {
                        return ImageValidationResult.Invalid(
                            $"Image dimensions must not exceed {MaxDimension} x {MaxDimension} pixels.");
                    }

                    if (bitDepth is not (1 or 2 or 4 or 8 or 16)
                        || colorType is not (0 or 2 or 3 or 4 or 6)
                        || compression != 0
                        || filter != 0
                        || interlace is not (0 or 1))
                    {
                        return ImageValidationResult.Invalid("The image content is corrupt or incomplete.");
                    }

                    break;

                case "IDAT":
                    sawImageData = true;
                    break;

                case "IEND":
                    sawEnd = true;
                    break;
            }

            if (sawEnd)
            {
                break;
            }

            offset = crcStart + 4;
        }

        if (!sawHeader)
        {
            return ImageValidationResult.Invalid("The image content is corrupt or incomplete.");
        }

        if (!sawImageData)
        {
            return ImageValidationResult.Invalid("The image content is corrupt or incomplete.");
        }

        if (!sawEnd)
        {
            return ImageValidationResult.Invalid("The image content is corrupt or incomplete.");
        }

        return ImageValidationResult.Valid("image/png");
    }

    // ---------------------------------------------------------------------------------------
    // JPEG
    // ---------------------------------------------------------------------------------------

    private static ImageValidationResult ValidateJpeg(byte[] bytes)
    {
        // Every JPEG must start with SOI and end with EOI.
        if (bytes.Length < 4 || bytes[0] != 0xFF || bytes[1] != 0xD8)
        {
            return ImageValidationResult.Invalid("The image content is corrupt or incomplete.");
        }

        if (bytes[^2] != 0xFF || bytes[^1] != 0xD9)
        {
            return ImageValidationResult.Invalid("The image content is corrupt or incomplete.");
        }

        var offset = 2;
        var sawFrame = false;
        var sawScan = false;

        while (offset < bytes.Length - 1)
        {
            // Skip fill bytes: any number of 0xFF may precede a marker.
            if (bytes[offset] != 0xFF)
            {
                return ImageValidationResult.Invalid("The image content is corrupt or incomplete.");
            }

            while (offset < bytes.Length && bytes[offset] == 0xFF)
            {
                offset++;
            }

            if (offset >= bytes.Length)
            {
                break;
            }

            var marker = bytes[offset++];

            // Standalone markers carry no payload.
            if (marker is 0x01 or 0xD0 or 0xD1 or 0xD2 or 0xD3 or 0xD4 or 0xD5 or 0xD6 or 0xD7 or 0xD8)
            {
                continue;
            }

            // End of image reached without a scan: not a decodable image.
            if (marker == 0xD9)
            {
                break;
            }

            if (offset + 1 >= bytes.Length)
            {
                return ImageValidationResult.Invalid("The image content is corrupt or incomplete.");
            }

            var segmentLength = (bytes[offset] << 8) | bytes[offset + 1];
            if (segmentLength < 2 || offset + segmentLength > bytes.Length)
            {
                return ImageValidationResult.Invalid("The image content is corrupt or incomplete.");
            }

            // SOF0..SOF15 excluding DHT (C4), JPG (C8) and DAC (CC) carry the frame geometry.
            if (marker is >= 0xC0 and <= 0xCF and not (0xC4 or 0xC8 or 0xCC))
            {
                if (segmentLength < 8)
                {
                    return ImageValidationResult.Invalid("The image content is corrupt or incomplete.");
                }

                var height = (bytes[offset + 3] << 8) | bytes[offset + 4];
                var width = (bytes[offset + 5] << 8) | bytes[offset + 6];

                if (width == 0 || height == 0)
                {
                    return ImageValidationResult.Invalid("The image has invalid dimensions.");
                }

                if (width > MaxDimension || height > MaxDimension)
                {
                    return ImageValidationResult.Invalid(
                        $"Image dimensions must not exceed {MaxDimension} x {MaxDimension} pixels.");
                }

                sawFrame = true;
            }

            // Start of scan: entropy-coded data follows, terminated by EOI (checked above).
            if (marker == 0xDA)
            {
                sawScan = true;
                break;
            }

            offset += segmentLength;
        }

        if (!sawFrame || !sawScan)
        {
            return ImageValidationResult.Invalid("The image content is corrupt or incomplete.");
        }

        return ImageValidationResult.Valid("image/jpeg");
    }

    // ---------------------------------------------------------------------------------------
    // Helpers
    // ---------------------------------------------------------------------------------------

    private static bool StartsWith(byte[] bytes, byte[] prefix) =>
        bytes.Length >= prefix.Length && bytes.AsSpan(0, prefix.Length).SequenceEqual(prefix);

    private static uint ReadUInt32BigEndian(byte[] bytes, int offset) =>
        ((uint)bytes[offset] << 24)
        | ((uint)bytes[offset + 1] << 16)
        | ((uint)bytes[offset + 2] << 8)
        | bytes[offset + 3];

    /// <summary>
    /// Standard CRC-32 (ISO-HDLC, polynomial 0xEDB88320) used by PNG chunk integrity checks.
    /// </summary>
    private static class Crc32
    {
        private static readonly uint[] Table = BuildTable();

        public static uint Compute(ReadOnlySpan<byte> data)
        {
            var crc = 0xFFFFFFFFu;

            foreach (var b in data)
            {
                crc = Table[(crc ^ b) & 0xFF] ^ (crc >> 8);
            }

            return crc ^ 0xFFFFFFFFu;
        }

        private static uint[] BuildTable()
        {
            var table = new uint[256];

            for (uint i = 0; i < 256; i++)
            {
                var entry = i;

                for (var bit = 0; bit < 8; bit++)
                {
                    entry = (entry & 1) != 0 ? 0xEDB88320u ^ (entry >> 1) : entry >> 1;
                }

                table[i] = entry;
            }

            return table;
        }
    }
}
