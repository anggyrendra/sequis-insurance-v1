using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Sequis.Insurance.Api.Configuration;
using Sequis.Insurance.Application.Applications;
using Sequis.Insurance.Application.Common;
using Sequis.Insurance.Application.Dashboard;

namespace Sequis.Insurance.Api.Controllers;

/// <summary>
/// Dashboard endpoints (Section 5). The dashboard page itself is public, so the table feed
/// is anonymous; the summary endpoint is restricted to users holding the
/// <c>DashboardViewer</c> role, which newly registered accounts do not have (hence 403).
/// </summary>
[ApiController]
[Route("api/dashboard")]
[Produces("application/json")]
public sealed class DashboardController : ControllerBase
{
    private readonly IDashboardService _dashboardService;
    private readonly IApplicationService _applicationService;

    public DashboardController(
        IDashboardService dashboardService,
        IApplicationService applicationService)
    {
        _dashboardService = dashboardService;
        _applicationService = applicationService;
    }

    /// <summary>Returns the five summary counters.</summary>
    /// <remarks>
    /// Requires the <c>DashboardViewer</c> role. A freshly registered user only has the
    /// <c>User</c> role and therefore receives 403.
    /// </remarks>
    /// <response code="200">Total, Submitted, Underwriting, Approved and Rejected counts.</response>
    /// <response code="401">Missing, expired or invalid access token.</response>
    /// <response code="403">The caller is authenticated but lacks the DashboardViewer role.</response>
    [HttpGet("summary")]
    [Authorize(Policy = Policies.DashboardAccess)]
    [ProducesResponseType(typeof(DashboardSummaryResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status403Forbidden)]
    public async Task<IActionResult> GetSummary(CancellationToken cancellationToken)
    {
        var summary = await _dashboardService.GetSummaryAsync(cancellationToken);
        return Ok(summary);
    }

    /// <summary>Returns the paginated table feed used by the public dashboard.</summary>
    /// <remarks>
    /// Same pagination contract as <c>GET /api/applications</c> but without requiring a token,
    /// because the dashboard page is open to the public (Section 5).
    /// </remarks>
    /// <response code="200">A page of applications wrapped in a <c>data</c> array.</response>
    /// <response code="400">A query parameter was out of range or unsupported.</response>
    [HttpGet("applications")]
    [AllowAnonymous]
    [ProducesResponseType(typeof(PagedResponse<ApplicationResponse>), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> GetApplications(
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
}
