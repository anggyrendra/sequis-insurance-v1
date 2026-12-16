using System.Text;
using FluentAssertions;
using Sequis.Insurance.Application.Images;
using Sequis.Insurance.Domain.Entities;
using Sequis.Insurance.Infrastructure.Security;

namespace Sequis.Insurance.UnitTests.Infrastructure;

/// <summary>
/// Section 4 requires that uploads are validated by <em>content</em>: the magic bytes must match
/// and the payload must genuinely decode. These tests build real PNG and JPEG byte streams -
/// including correct chunk CRC-32 values - so the validator is exercised against authentic
/// structures rather than header stubs.
/// </summary>
public sealed class ImageContentValidatorTests
{
    private static readonly ImageContentValidator Validator = new();

    private static readonly byte[] PngSignature = { 0x89, 0x50, 0x4E, 0x47, 0x0D, 0x0A, 0x1A, 0x0A };

    // -------------------------------------------------------------------------------------------
    // Contract
    // -------------------------------------------------------------------------------------------

    [Fact]
    public void MaxFileSizeBytes_matches_the_domain_entity_ceiling()
    {
        Validator.MaxFileSizeBytes.Should().Be(5L * 1024 * 1024);
        Validator.MaxFileSizeBytes.Should().Be(ApplicationImage.MaxFileSizeBytes);
    }

    // -------------------------------------------------------------------------------------------
    // PNG - happy paths
    // -------------------------------------------------------------------------------------------

    [Fact]
    public async Task Valid_png_is_accepted_and_reports_the_png_content_type()
    {
        var png = BuildPng(640, 480);

        var result = await Validator.ValidateAsync(new MemoryStream(png), "photo.png");

        result.IsValid.Should().BeTrue();
        result.DetectedContentType.Should().Be("image/png");
        result.Error.Should().BeNull();
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(2, 0)]
    [InlineData(4, 0)]
    [InlineData(8, 0)]
    [InlineData(16, 0)]
    [InlineData(8, 2)]
    [InlineData(8, 3)]
    [InlineData(8, 4)]
    [InlineData(8, 6)]
    [InlineData(16, 6)]
    public async Task Png_with_every_legal_bit_depth_and_colour_type_is_accepted(byte bitDepth, byte colorType)
    {
        var png = BuildPng(32, 32, bitDepth: bitDepth, colorType: colorType);

        var result = await Validator.ValidateAsync(new MemoryStream(png), "image.png");

        result.IsValid.Should().BeTrue();
        result.DetectedContentType.Should().Be("image/png");
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task Png_with_either_interlace_method_is_accepted(byte interlace)
    {
        var png = BuildPng(16, 16, interlace: interlace);

        var result = await Validator.ValidateAsync(new MemoryStream(png), "image.png");

        result.IsValid.Should().BeTrue();
    }

    [Fact]
    public async Task Png_at_the_exact_dimension_ceiling_is_accepted()
    {
        var png = BuildPng(12_000, 12_000);

        var result = await Validator.ValidateAsync(new MemoryStream(png), "huge.png");

        result.IsValid.Should().BeTrue();
    }

    [Fact]
    public async Task Png_with_extra_ancillary_chunks_is_accepted()
    {
        var png = BuildPng(64, 64, extraChunks: new[] { ("tEXt", Encoding.ASCII.GetBytes("Comment\0hello")) });

        var result = await Validator.ValidateAsync(new MemoryStream(png), "image.png");

        result.IsValid.Should().BeTrue();
    }

    [Fact]
    public async Task Png_with_multiple_idat_chunks_is_accepted()
    {
        var png = BuildPng(64, 64, idatChunks: 3);

        var result = await Validator.ValidateAsync(new MemoryStream(png), "image.png");

        result.IsValid.Should().BeTrue();
    }

    // -------------------------------------------------------------------------------------------
    // PNG - corruption and structural failures
    // -------------------------------------------------------------------------------------------

    [Fact]
    public async Task Png_with_a_broken_chunk_crc_is_rejected()
    {
        var png = BuildPng(64, 64);

        // Flip one byte inside the IDAT payload without recomputing the CRC: only a real
        // decode catches this, a magic-byte sniff would let it through.
        var idatIndex = IndexOf(png, Encoding.ASCII.GetBytes("IDAT"));
        png[idatIndex + 6] ^= 0xFF;

        var result = await Validator.ValidateAsync(new MemoryStream(png), "image.png");

        result.IsValid.Should().BeFalse();
        result.Error.Should().Be("The image content is corrupt or incomplete.");
    }

    [Fact]
    public async Task Png_truncated_before_iend_is_rejected()
    {
        var png = BuildPng(64, 64);
        var truncated = png[..^6];

        var result = await Validator.ValidateAsync(new MemoryStream(truncated), "image.png");

        result.IsValid.Should().BeFalse();
        result.Error.Should().Be("The image content is corrupt or incomplete.");
    }

    [Fact]
    public async Task Png_without_any_idat_chunk_is_rejected()
    {
        var png = BuildPng(64, 64, idatChunks: 0);

        var result = await Validator.ValidateAsync(new MemoryStream(png), "image.png");

        result.IsValid.Should().BeFalse();
        result.Error.Should().Be("The image content is corrupt or incomplete.");
    }

    [Fact]
    public async Task Png_without_iend_is_rejected()
    {
        var png = BuildPng(64, 64, includeIend: false);

        var result = await Validator.ValidateAsync(new MemoryStream(png), "image.png");

        result.IsValid.Should().BeFalse();
        result.Error.Should().Be("The image content is corrupt or incomplete.");
    }

    [Fact]
    public async Task Png_that_is_only_the_signature_is_rejected()
    {
        var result = await Validator.ValidateAsync(new MemoryStream(PngSignature), "image.png");

        result.IsValid.Should().BeFalse();
        result.Error.Should().Be("The image content is corrupt or incomplete.");
    }

    [Fact]
    public async Task Png_with_a_duplicate_ihdr_is_rejected()
    {
        var png = BuildPng(64, 64, extraChunks: new[] { ("IHDR", BuildIhdrData(8, 8)) });

        var result = await Validator.ValidateAsync(new MemoryStream(png), "image.png");

        result.IsValid.Should().BeFalse();
        result.Error.Should().Be("The image content is corrupt or incomplete.");
    }

    [Fact]
    public async Task Png_with_an_ihdr_of_the_wrong_length_is_rejected()
    {
        var png = BuildPng(64, 64, ihdrOverride: BuildIhdrData(64, 64)[..12]);

        var result = await Validator.ValidateAsync(new MemoryStream(png), "image.png");

        result.IsValid.Should().BeFalse();
        result.Error.Should().Be("The image content is corrupt or incomplete.");
    }

    [Fact]
    public async Task Png_with_zero_width_is_rejected_as_invalid_dimensions()
    {
        var png = BuildPng(0, 64);

        var result = await Validator.ValidateAsync(new MemoryStream(png), "image.png");

        result.IsValid.Should().BeFalse();
        result.Error.Should().Be("The image has invalid dimensions.");
    }

    [Fact]
    public async Task Png_with_zero_height_is_rejected_as_invalid_dimensions()
    {
        var png = BuildPng(64, 0);

        var result = await Validator.ValidateAsync(new MemoryStream(png), "image.png");

        result.IsValid.Should().BeFalse();
        result.Error.Should().Be("The image has invalid dimensions.");
    }

    [Fact]
    public async Task Png_wider_than_the_dimension_ceiling_is_rejected()
    {
        var png = BuildPng(12_001, 64);

        var result = await Validator.ValidateAsync(new MemoryStream(png), "image.png");

        result.IsValid.Should().BeFalse();
        result.Error.Should().Be("Image dimensions must not exceed 12000 x 12000 pixels.");
    }

    [Fact]
    public async Task Png_taller_than_the_dimension_ceiling_is_rejected()
    {
        var png = BuildPng(64, 12_001);

        var result = await Validator.ValidateAsync(new MemoryStream(png), "image.png");

        result.IsValid.Should().BeFalse();
        result.Error.Should().Be("Image dimensions must not exceed 12000 x 12000 pixels.");
    }

    [Fact]
    public async Task Png_with_an_illegal_bit_depth_is_rejected()
    {
        var png = BuildPng(64, 64, bitDepth: 7);

        var result = await Validator.ValidateAsync(new MemoryStream(png), "image.png");

        result.IsValid.Should().BeFalse();
        result.Error.Should().Be("The image content is corrupt or incomplete.");
    }

    [Fact]
    public async Task Png_with_an_illegal_colour_type_is_rejected()
    {
        var png = BuildPng(64, 64, colorType: 5);

        var result = await Validator.ValidateAsync(new MemoryStream(png), "image.png");

        result.IsValid.Should().BeFalse();
        result.Error.Should().Be("The image content is corrupt or incomplete.");
    }

    [Fact]
    public async Task Png_with_a_non_zero_compression_method_is_rejected()
    {
        var png = BuildPng(64, 64, compression: 1);

        var result = await Validator.ValidateAsync(new MemoryStream(png), "image.png");

        result.IsValid.Should().BeFalse();
        result.Error.Should().Be("The image content is corrupt or incomplete.");
    }

    [Fact]
    public async Task Png_with_a_non_zero_filter_method_is_rejected()
    {
        var png = BuildPng(64, 64, filter: 1);

        var result = await Validator.ValidateAsync(new MemoryStream(png), "image.png");

        result.IsValid.Should().BeFalse();
        result.Error.Should().Be("The image content is corrupt or incomplete.");
    }

    [Fact]
    public async Task Png_with_an_illegal_interlace_method_is_rejected()
    {
        var png = BuildPng(64, 64, interlace: 2);

        var result = await Validator.ValidateAsync(new MemoryStream(png), "image.png");

        result.IsValid.Should().BeFalse();
        result.Error.Should().Be("The image content is corrupt or incomplete.");
    }

    [Fact]
    public async Task Png_declaring_an_impossible_chunk_length_is_rejected()
    {
        var png = BuildPng(64, 64);

        // Overwrite the IEND length with 0xFFFFFFFF, which exceeds int.MaxValue.
        var iendIndex = IndexOf(png, Encoding.ASCII.GetBytes("IEND"));
        png[iendIndex - 4] = 0xFF;
        png[iendIndex - 3] = 0xFF;
        png[iendIndex - 2] = 0xFF;
        png[iendIndex - 1] = 0xFF;

        var result = await Validator.ValidateAsync(new MemoryStream(png), "image.png");

        result.IsValid.Should().BeFalse();
        result.Error.Should().Be("The image content is corrupt or incomplete.");
    }

    // -------------------------------------------------------------------------------------------
    // JPEG - happy paths
    // -------------------------------------------------------------------------------------------

    [Fact]
    public async Task Valid_jpeg_is_accepted_and_reports_the_jpeg_content_type()
    {
        var jpeg = BuildJpeg(1024, 768);

        var result = await Validator.ValidateAsync(new MemoryStream(jpeg), "photo.jpg");

        result.IsValid.Should().BeTrue();
        result.DetectedContentType.Should().Be("image/jpeg");
        result.Error.Should().BeNull();
    }

    [Fact]
    public async Task Jpeg_with_a_jpeg_extension_is_accepted()
    {
        var jpeg = BuildJpeg(100, 100);

        var result = await Validator.ValidateAsync(new MemoryStream(jpeg), "photo.jpeg");

        result.IsValid.Should().BeTrue();
        result.DetectedContentType.Should().Be("image/jpeg");
    }

    [Fact]
    public async Task Jpeg_at_the_exact_dimension_ceiling_is_accepted()
    {
        var jpeg = BuildJpeg(12_000, 12_000);

        var result = await Validator.ValidateAsync(new MemoryStream(jpeg), "huge.jpg");

        result.IsValid.Should().BeTrue();
    }

    [Fact]
    public async Task Jpeg_with_fill_bytes_before_a_marker_is_accepted()
    {
        var jpeg = BuildJpeg(320, 240, fillBytesBeforeFrame: 3);

        var result = await Validator.ValidateAsync(new MemoryStream(jpeg), "photo.jpg");

        result.IsValid.Should().BeTrue();
    }

    [Fact]
    public async Task Jpeg_with_restart_markers_is_accepted()
    {
        var jpeg = BuildJpeg(320, 240, includeRestartMarker: true);

        var result = await Validator.ValidateAsync(new MemoryStream(jpeg), "photo.jpg");

        result.IsValid.Should().BeTrue();
    }

    [Fact]
    public async Task Jpeg_with_a_progressive_frame_header_is_accepted()
    {
        var jpeg = BuildJpeg(320, 240, frameMarker: 0xC2);

        var result = await Validator.ValidateAsync(new MemoryStream(jpeg), "photo.jpg");

        result.IsValid.Should().BeTrue();
    }

    // -------------------------------------------------------------------------------------------
    // JPEG - corruption and structural failures
    // -------------------------------------------------------------------------------------------

    [Fact]
    public async Task Jpeg_without_an_end_of_image_marker_is_rejected()
    {
        var jpeg = BuildJpeg(320, 240);
        jpeg[^2] = 0x00;
        jpeg[^1] = 0x00;

        var result = await Validator.ValidateAsync(new MemoryStream(jpeg), "photo.jpg");

        result.IsValid.Should().BeFalse();
        result.Error.Should().Be("The image content is corrupt or incomplete.");
    }

    [Fact]
    public async Task Jpeg_without_a_frame_header_is_rejected()
    {
        var jpeg = BuildJpeg(320, 240, includeFrame: false);

        var result = await Validator.ValidateAsync(new MemoryStream(jpeg), "photo.jpg");

        result.IsValid.Should().BeFalse();
        result.Error.Should().Be("The image content is corrupt or incomplete.");
    }

    [Fact]
    public async Task Jpeg_without_a_start_of_scan_marker_is_rejected()
    {
        var jpeg = BuildJpeg(320, 240, includeScan: false);

        var result = await Validator.ValidateAsync(new MemoryStream(jpeg), "photo.jpg");

        result.IsValid.Should().BeFalse();
        result.Error.Should().Be("The image content is corrupt or incomplete.");
    }

    [Fact]
    public async Task Jpeg_missing_the_second_signature_byte_is_rejected_as_unsupported()
    {
        var jpeg = BuildJpeg(320, 240);
        jpeg[1] = 0x00;

        var result = await Validator.ValidateAsync(new MemoryStream(jpeg), "photo.jpg");

        result.IsValid.Should().BeFalse();
        result.Error.Should().Be("Unsupported file format. Only JPG, JPEG and PNG images are accepted.");
    }

    [Fact]
    public async Task Jpeg_with_zero_height_is_rejected_as_invalid_dimensions()
    {
        var jpeg = BuildJpeg(320, 0);

        var result = await Validator.ValidateAsync(new MemoryStream(jpeg), "photo.jpg");

        result.IsValid.Should().BeFalse();
        result.Error.Should().Be("The image has invalid dimensions.");
    }

    [Fact]
    public async Task Jpeg_with_zero_width_is_rejected_as_invalid_dimensions()
    {
        var jpeg = BuildJpeg(0, 240);

        var result = await Validator.ValidateAsync(new MemoryStream(jpeg), "photo.jpg");

        result.IsValid.Should().BeFalse();
        result.Error.Should().Be("The image has invalid dimensions.");
    }

    [Fact]
    public async Task Jpeg_wider_than_the_dimension_ceiling_is_rejected()
    {
        var jpeg = BuildJpeg(20_000, 240);

        var result = await Validator.ValidateAsync(new MemoryStream(jpeg), "photo.jpg");

        result.IsValid.Should().BeFalse();
        result.Error.Should().Be("Image dimensions must not exceed 12000 x 12000 pixels.");
    }

    [Fact]
    public async Task Jpeg_with_an_impossible_segment_length_is_rejected()
    {
        var jpeg = BuildJpeg(320, 240);

        // The APP0 segment starts at offset 2 (0xFF 0xE0) and its length sits at offset 4.
        jpeg[4] = 0xFF;
        jpeg[5] = 0xFF;

        var result = await Validator.ValidateAsync(new MemoryStream(jpeg), "photo.jpg");

        result.IsValid.Should().BeFalse();
        result.Error.Should().Be("The image content is corrupt or incomplete.");
    }

    [Fact]
    public async Task Jpeg_with_a_garbage_byte_where_a_marker_is_expected_is_rejected()
    {
        var jpeg = BuildJpeg(320, 240);
        // Offset 20 is where the DQT marker begins, right after the 16-byte APP0 segment.
        jpeg[20] = 0x42;

        var result = await Validator.ValidateAsync(new MemoryStream(jpeg), "photo.jpg");

        result.IsValid.Should().BeFalse();
        result.Error.Should().Be("The image content is corrupt or incomplete.");
    }

    [Fact]
    public async Task Jpeg_with_a_truncated_frame_header_is_rejected()
    {
        var jpeg = BuildJpeg(320, 240, frameSegmentLength: 6);

        var result = await Validator.ValidateAsync(new MemoryStream(jpeg), "photo.jpg");

        result.IsValid.Should().BeFalse();
        result.Error.Should().Be("The image content is corrupt or incomplete.");
    }

    // -------------------------------------------------------------------------------------------
    // Non-image payloads
    // -------------------------------------------------------------------------------------------

    [Theory]
    [InlineData("%PDF-1.7\n%âãÏÓ\n1 0 obj", "document.pdf")]
    [InlineData("PK\u0003\u0004\u0014\u0000\u0000\u0000", "archive.zip")]
    [InlineData("GIF89a\u0001\u0000\u0001\u0000", "animation.gif")]
    [InlineData("RIFF\u0000\u0000\u0000\u0000WEBPVP8 ", "picture.webp")]
    [InlineData("BM\u0000\u0000\u0000\u0000\u0000\u0000\u0000", "bitmap.bmp")]
    [InlineData("plain text that is definitely not an image", "notes.txt")]
    [InlineData("<?xml version=\"1.0\"?><svg/>", "vector.svg")]
    public async Task Non_image_payloads_are_rejected_even_when_the_name_looks_like_an_image(
        string payload,
        string fileName)
    {
        var bytes = Encoding.UTF8.GetBytes(payload);

        var result = await Validator.ValidateAsync(new MemoryStream(bytes), fileName);

        result.IsValid.Should().BeFalse();
        result.DetectedContentType.Should().BeNull();
        result.Error.Should().Be("Unsupported file format. Only JPG, JPEG and PNG images are accepted.");
    }

    [Fact]
    public async Task A_pdf_renamed_to_dot_png_is_still_rejected()
    {
        var bytes = Encoding.UTF8.GetBytes("%PDF-1.7\nnot really an image\n%%EOF");

        var result = await Validator.ValidateAsync(new MemoryStream(bytes), "invoice.png");

        result.IsValid.Should().BeFalse();
        result.Error.Should().Be("Unsupported file format. Only JPG, JPEG and PNG images are accepted.");
    }

    [Fact]
    public async Task A_valid_png_is_accepted_regardless_of_the_declared_file_name()
    {
        var png = BuildPng(48, 48);

        var result = await Validator.ValidateAsync(new MemoryStream(png), "payload.exe");

        result.IsValid.Should().BeTrue();
        result.DetectedContentType.Should().Be("image/png");
    }

    // -------------------------------------------------------------------------------------------
    // Empty / unreadable input and the size ceiling
    // -------------------------------------------------------------------------------------------

    [Fact]
    public async Task An_empty_stream_is_rejected()
    {
        var result = await Validator.ValidateAsync(new MemoryStream(Array.Empty<byte>()), "empty.png");

        result.IsValid.Should().BeFalse();
        result.Error.Should().Be("The uploaded file is empty.");
    }

    [Fact]
    public async Task A_null_stream_is_rejected_without_throwing()
    {
        var result = await Validator.ValidateAsync(null!, "image.png");

        result.IsValid.Should().BeFalse();
        result.Error.Should().Be("The uploaded file could not be read.");
    }

    [Fact]
    public async Task An_unreadable_stream_is_rejected_without_throwing()
    {
        using var stream = new UnreadableStream();

        var result = await Validator.ValidateAsync(stream, "image.png");

        result.IsValid.Should().BeFalse();
        result.Error.Should().Be("The uploaded file could not be read.");
    }

    [Fact]
    public async Task A_payload_one_byte_over_the_size_limit_is_rejected()
    {
        var payload = new byte[(5L * 1024 * 1024) + 1];
        PngSignature.CopyTo(payload, 0);

        var result = await Validator.ValidateAsync(new MemoryStream(payload), "huge.png");

        result.IsValid.Should().BeFalse();
        result.Error.Should().Be("The uploaded file exceeds the 5 MB limit.");
    }

    [Fact]
    public async Task A_payload_exactly_at_the_size_limit_is_not_rejected_for_its_size()
    {
        // Exactly 5 MB, filled with a PNG signature followed by zeroes: the size check passes and
        // the structural check is what rejects it.
        var payload = new byte[5L * 1024 * 1024];
        PngSignature.CopyTo(payload, 0);

        var result = await Validator.ValidateAsync(new MemoryStream(payload), "huge.png");

        result.IsValid.Should().BeFalse();
        result.Error.Should().Be("The image content is corrupt or incomplete.");
    }

    [Fact]
    public async Task Cancellation_is_observed()
    {
        var png = BuildPng(64, 64);
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var act = async () => await Validator.ValidateAsync(new MemoryStream(png), "image.png", cts.Token);

        await act.Should().ThrowAsync<OperationCanceledException>();
    }

    // -------------------------------------------------------------------------------------------
    // PNG fixture builder
    // -------------------------------------------------------------------------------------------

    private static byte[] BuildPng(
        uint width,
        uint height,
        byte bitDepth = 8,
        byte colorType = 6,
        byte compression = 0,
        byte filter = 0,
        byte interlace = 0,
        int idatChunks = 1,
        bool includeIend = true,
        (string Type, byte[] Data)[]? extraChunks = null,
        byte[]? ihdrOverride = null)
    {
        using var stream = new MemoryStream();
        stream.Write(PngSignature, 0, PngSignature.Length);

        var ihdr = ihdrOverride ?? BuildIhdrData(
            width, height, bitDepth, colorType, compression, filter, interlace);
        WriteChunk(stream, "IHDR", ihdr);

        if (extraChunks is not null)
        {
            foreach (var (type, data) in extraChunks)
            {
                WriteChunk(stream, type, data);
            }
        }

        // A minimal zlib stream: header 0x78 0x9C, empty deflate block, Adler-32 trailer.
        var idat = new byte[] { 0x78, 0x9C, 0x03, 0x00, 0x00, 0x00, 0x00, 0x01 };

        for (var i = 0; i < idatChunks; i++)
        {
            WriteChunk(stream, "IDAT", idat);
        }

        if (includeIend)
        {
            WriteChunk(stream, "IEND", Array.Empty<byte>());
        }

        return stream.ToArray();
    }

    private static byte[] BuildIhdrData(
        uint width,
        uint height,
        byte bitDepth = 8,
        byte colorType = 6,
        byte compression = 0,
        byte filter = 0,
        byte interlace = 0)
    {
        var data = new byte[13];
        WriteUInt32BigEndian(data, 0, width);
        WriteUInt32BigEndian(data, 4, height);
        data[8] = bitDepth;
        data[9] = colorType;
        data[10] = compression;
        data[11] = filter;
        data[12] = interlace;
        return data;
    }

    private static void WriteChunk(Stream stream, string type, byte[] data)
    {
        var lengthBytes = new byte[4];
        WriteUInt32BigEndian(lengthBytes, 0, (uint)data.Length);
        stream.Write(lengthBytes, 0, 4);

        var typeBytes = Encoding.ASCII.GetBytes(type);
        stream.Write(typeBytes, 0, 4);
        stream.Write(data, 0, data.Length);

        var crcInput = new byte[4 + data.Length];
        typeBytes.CopyTo(crcInput, 0);
        data.CopyTo(crcInput, 4);

        var crcBytes = new byte[4];
        WriteUInt32BigEndian(crcBytes, 0, Crc32(crcInput));
        stream.Write(crcBytes, 0, 4);
    }

    // -------------------------------------------------------------------------------------------
    // JPEG fixture builder
    // -------------------------------------------------------------------------------------------

    private static byte[] BuildJpeg(
        int width,
        int height,
        bool includeFrame = true,
        bool includeScan = true,
        byte frameMarker = 0xC0,
        int frameSegmentLength = 17,
        int fillBytesBeforeFrame = 0,
        bool includeRestartMarker = false)
    {
        using var stream = new MemoryStream();

        // SOI
        stream.WriteByte(0xFF);
        stream.WriteByte(0xD8);

        // APP0 / JFIF
        WriteJpegSegment(stream, 0xE0, new byte[]
        {
            (byte)'J', (byte)'F', (byte)'I', (byte)'F', 0x00,
            0x01, 0x01, 0x00,
            0x00, 0x01, 0x00, 0x01,
            0x00, 0x00
        });

        // DQT (irrelevant to the parser but realistic)
        WriteJpegSegment(stream, 0xDB, new byte[] { 0x00 }.Concat(Enumerable.Repeat((byte)0x10, 64)).ToArray());

        if (includeFrame)
        {
            for (var i = 0; i < fillBytesBeforeFrame; i++)
            {
                stream.WriteByte(0xFF);
            }

            var frame = new byte[frameSegmentLength - 2];
            if (frame.Length >= 6)
            {
                frame[0] = 8;                      // sample precision
                frame[1] = (byte)(height >> 8);    // height high
                frame[2] = (byte)(height & 0xFF);  // height low
                frame[3] = (byte)(width >> 8);     // width high
                frame[4] = (byte)(width & 0xFF);   // width low
                frame[5] = 3;                      // component count
            }

            WriteJpegSegment(stream, frameMarker, frame);
        }

        if (includeScan)
        {
            var scan = new byte[]
            {
                0x03,
                0x01, 0x00,
                0x02, 0x11,
                0x03, 0x11,
                0x00, 0x3F, 0x00
            };

            WriteJpegSegment(stream, 0xDA, scan);

            // Entropy-coded data. The validator stops at SOS, so the contents are irrelevant.
            for (var i = 0; i < 16; i++)
            {
                stream.WriteByte((byte)(i * 7 % 251));
            }

            if (includeRestartMarker)
            {
                stream.WriteByte(0xFF);
                stream.WriteByte(0xD0);
                stream.WriteByte(0x11);
                stream.WriteByte(0x22);
            }
        }

        // EOI
        stream.WriteByte(0xFF);
        stream.WriteByte(0xD9);

        return stream.ToArray();
    }

    private static void WriteJpegSegment(Stream stream, byte marker, byte[] payload)
    {
        stream.WriteByte(0xFF);
        stream.WriteByte(marker);

        var length = payload.Length + 2;
        stream.WriteByte((byte)(length >> 8));
        stream.WriteByte((byte)(length & 0xFF));
        stream.Write(payload, 0, payload.Length);
    }

    // -------------------------------------------------------------------------------------------
    // Helpers
    // -------------------------------------------------------------------------------------------

    private static void WriteUInt32BigEndian(byte[] buffer, int offset, uint value)
    {
        buffer[offset] = (byte)(value >> 24);
        buffer[offset + 1] = (byte)(value >> 16);
        buffer[offset + 2] = (byte)(value >> 8);
        buffer[offset + 3] = (byte)value;
    }

    private static int IndexOf(byte[] haystack, byte[] needle)
    {
        for (var i = 0; i <= haystack.Length - needle.Length; i++)
        {
            var match = true;
            for (var j = 0; j < needle.Length; j++)
            {
                if (haystack[i + j] != needle[j])
                {
                    match = false;
                    break;
                }
            }

            if (match)
            {
                return i;
            }
        }

        return -1;
    }

    /// <summary>Standard CRC-32 (ISO-HDLC, polynomial 0xEDB88320) as used by PNG.</summary>
    private static uint Crc32(byte[] data)
    {
        var crc = 0xFFFFFFFFu;

        foreach (var b in data)
        {
            crc ^= b;
            for (var bit = 0; bit < 8; bit++)
            {
                crc = (crc & 1) != 0 ? 0xEDB88320u ^ (crc >> 1) : crc >> 1;
            }
        }

        return crc ^ 0xFFFFFFFFu;
    }

    /// <summary>A stream that reports itself as unreadable, mimicking a closed or write-only body.</summary>
    private sealed class UnreadableStream : Stream
    {
        public override bool CanRead => false;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => 0;

        public override long Position
        {
            get => 0;
            set => throw new NotSupportedException();
        }

        public override void Flush() => throw new NotSupportedException();

        public override int Read(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException();

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) =>
            throw new NotSupportedException();
    }
}
