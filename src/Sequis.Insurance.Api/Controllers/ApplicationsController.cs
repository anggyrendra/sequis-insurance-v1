using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Sequis.Insurance.Api.Filters;
using Sequis.Insurance.Application.Applications;
using Sequis.Insurance.Application.Common;

namespace Sequis.Insurance.Api.Controllers;

/// <summary>
/// Insurance application CRUD (Section 3). Every endpoint requires a valid access token.
/// </summary>
[ApiController]
[Route("api/applications")]
[Authorize]
[Produces("application/json")]
public sealed class ApplicationsController : ControllerBase
{
    private readonly IApplicationService _applicationService;

    public ApplicationsController(IApplicationService applicationService)
    {
        _applicationService = applicationService;
    }

    /// <summary>Creates an application.</summary>
    /// <remarks>
    /// The status is always <c>Submitted</c> on creation; a status supplied in the body is
    /// ignored. Application numbers are unique, so a duplicate returns 409.
    /// </remarks>
    /// <response code="201">The application was created.</response>
    /// <response code="400">The payload failed validation.</response>
    /// <response code="401">Missing, expired or invalid access token.</response>
    /// <response code="409">The application number is already in use.</response>
    [HttpPost]
    [ServiceFilter(typeof(ValidationFilter))]
    [ProducesResponseType(typeof(ApplicationResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Create(
        [FromBody] CreateApplicationRequest request,
        CancellationToken cancellationToken)
    {
        var created = await _applicationService.CreateAsync(request, cancellationToken);

        return CreatedAtAction(
            nameof(GetById),
            new { id = created.Id },
            created);
    }

    /// <summary>Returns a page of applications.</summary>
    /// <remarks>
    /// <c>page</c> is 1-based (default 1), <c>pageSize</c> is 1-100 (default 10),
    /// <c>status</c> filters by lifecycle state and <c>sort</c> accepts only
    /// <c>createdAt asc</c> or <c>createdAt desc</c> (default desc).
    /// </remarks>
    /// <response code="200">A page of applications wrapped in a <c>data</c> array.</response>
    /// <response code="400">A query parameter was out of range or unsupported.</response>
    /// <response code="401">Missing, expired or invalid access token.</response>
    [HttpGet]
    [ProducesResponseType(typeof(PagedResponse<ApplicationResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    public async Task<IActionResult> GetAll(
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = ApplicationQuery.DefaultPageSize,
        [FromQuery] string? status = null,
        [FromQuery] string? sort = null,
        [FromQuery] string? search = null,
        CancellationToken cancellationToken = default)
    {
        var query = new ApplicationQuery
        {
            Page = page,
            PageSize = pageSize,
            Status = status,
            Sort = sort,
            Search = search
        };

        var result = await _applicationService.GetPagedAsync(query, cancellationToken);

        return Ok(PagedResponse<ApplicationResponse>.From(result, item => item));
    }

    /// <summary>Returns a single application by identifier.</summary>
    /// <response code="200">The application.</response>
    /// <response code="401">Missing, expired or invalid access token.</response>
    /// <response code="404">No application exists with that identifier.</response>
    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(ApplicationResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> GetById(Guid id, CancellationToken cancellationToken)
    {
        var application = await _applicationService.GetByIdAsync(id, cancellationToken);
        return Ok(application);
    }

    /// <summary>Updates an application.</summary>
    /// <remarks>
    /// When <c>status</c> is supplied it must be a legal transition
    /// (Submitted to Underwriting/Approved/Rejected, Underwriting to Approved/Rejected).
    /// Approved and Rejected are terminal. Illegal transitions return 400 and leave the
    /// record untouched.
    /// </remarks>
    /// <response code="200">The updated application.</response>
    /// <response code="400">Validation failed or the status transition is not allowed.</response>
    /// <response code="401">Missing, expired or invalid access token.</response>
    /// <response code="404">No application exists with that identifier.</response>
    /// <response code="409">The new application number is already in use.</response>
    [HttpPut("{id:guid}")]
    [ServiceFilter(typeof(ValidationFilter))]
    [ProducesResponseType(typeof(ApplicationResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    public async Task<IActionResult> Update(
        Guid id,
        [FromBody] UpdateApplicationRequest request,
        CancellationToken cancellationToken)
    {
        var updated = await _applicationService.UpdateAsync(id, request, cancellationToken);
        return Ok(updated);
    }

    /// <summary>Deletes an application and its images.</summary>
    /// <response code="204">The application was deleted.</response>
    /// <response code="401">Missing, expired or invalid access token.</response>
    /// <response code="404">No application exists with that identifier.</response>
    [HttpDelete("{id:guid}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status404NotFound)]
    public async Task<IActionResult> Delete(Guid id, CancellationToken cancellationToken)
    {
        await _applicationService.DeleteAsync(id, cancellationToken);
        return NoContent();
    }
}
