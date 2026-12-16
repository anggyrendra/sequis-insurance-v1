using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Sequis.Insurance.Application.Common;
using Sequis.Insurance.Application.Images;

namespace Sequis.Insurance.Api.Controllers;

/// <summary>
/// Application image endpoints (Section 4). Every endpoint requires a valid access token.
/// </summary>
[ApiController]
[Authorize]
[Produces("application/json")]
public sealed class ImagesController : ControllerBase
{
    /// <summary>Maximum accepted upload size: 5 MB.</summary>
    private const long MaxFileSizeBytes = 5L * 1024 * 1024;

    private readonly IImageService _imageService;

    public ImagesController(IImageService imageService)
    {
        _imageService = imageService;
    }

    /// <summary>Uploads an image for an application.</summary>
    /// <remarks>
    /// The file is sent as <c>multipart/form-data</c> in a field named <c>file</c>. Only PNG
    /// and JPEG are accepted, and the format is verified from the file's magic bytes plus a
    /// real decode attempt, never from the declared content type or the extension. Files
    /// larger than 5 MB are rejected with 413.
    /// </remarks>
    /// <response code="201">The image was stored; metadata is returned.</response>
    /// <response code="400">The file is missing, empty or not a valid PNG/JPEG.</response>
    /// <response code="401">Missing, expired or invalid access token.</response>
    /// <response code="404">No application exists with that identifier.</response>
    /// <response code="413">The file exceeds 5 MB.</response>
    [HttpPost("api/applications/{id:guid}/images")]
    [RequestSizeLimit(MaxFileSizeBytes + 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxFileSizeBytes + 1024 * 1024)]
    [Consumes("multipart/form-data")]
    [ProducesResponseType(typeof(ImageMetadataResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status413PayloadTooLarge)]
    public async Task<IActionResult> Upload(
        Guid id,
        IFormFile? file,
        CancellationToken cancellationToken)
    {
        if (file is null || file.Length == 0)
        {
            return BadRequest(new ValidationProblemDetails(
                new Dictionary<string, string[]>
                {
                    ["file"] = new[] { "A file must be supplied in the 'file' form field." }
                })
            {
                Status = StatusCodes.Status400BadRequest,
                Title = "One or more validation errors occurred.",
                Instance = HttpContext.Request.Path,
                Type = "https://httpstatuses.io/400"
            });
        }

        await using var stream = file.OpenReadStream();

        var metadata = await _imageService.UploadAsync(
            id,
            file.FileName,
            file.ContentType,
            stream,
            cancellationToken);

        return StatusCode(StatusCodes.Status201Created, metadata);
    }

    /// <summary>Lists the images attached to an application.</summary>
    /// <remarks>Only metadata is returned; the binary payload is served by <c>GET /api/images/{imageId}</c>.</remarks>
    /// <response code="200">Images wrapped in a <c>data</c> array.</response>
    /// <response code="401">Missing, expired or invalid access token.</response>
    /// <response code="404">No application exists with that identifier.</response>
    [HttpGet("api/applications/{id:guid}/images")]
    [ProducesResponseType(typeof(ListResponse<ImageMetadataResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetForApplication(Guid id, CancellationToken cancellationToken)
    {
        var images = await _imageService.GetForApplicationAsync(id, cancellationToken);
        return Ok(images);
    }

    /// <summary>Streams the original bytes of an image.</summary>
    /// <response code="200">The image content.</response>
    /// <response code="401">Missing, expired or invalid access token.</response>
    /// <response code="404">No image exists with that identifier.</response>
    [HttpGet("api/images/{imageId:guid}")]
    [Produces("image/png", "image/jpeg")]
    [ProducesResponseType(typeof(FileResult), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetContent(Guid imageId, CancellationToken cancellationToken)
    {
        var image = await _imageService.GetContentAsync(imageId, cancellationToken);

        // enableRangeProcessing lets browsers stream large images efficiently.
        return File(image.Data, image.ContentType, enableRangeProcessing: true);
    }

    /// <summary>Deletes an image.</summary>
    /// <response code="204">The image was deleted.</response>
    /// <response code="401">Missing, expired or invalid access token.</response>
    /// <response code="404">No image exists with that identifier.</response>
    [HttpDelete("api/images/{imageId:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(Guid imageId, CancellationToken cancellationToken)
    {
        await _imageService.DeleteAsync(imageId, cancellationToken);
        return NoContent();
    }
}
