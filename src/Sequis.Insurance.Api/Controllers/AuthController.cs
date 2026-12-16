using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Sequis.Insurance.Api.Filters;
using Sequis.Insurance.Application.Auth;

namespace Sequis.Insurance.Api.Controllers;

/// <summary>
/// Authentication endpoints (Section 1). Registration never returns tokens; login returns
/// an access token (15 minutes) and an opaque refresh token (7 days).
/// </summary>
[ApiController]
[Route("api/auth")]
[Produces("application/json")]
public sealed class AuthController : ControllerBase
{
    private readonly IAuthService _authService;

    public AuthController(IAuthService authService)
    {
        _authService = authService;
    }

    /// <summary>Creates a new user account.</summary>
    /// <remarks>
    /// The username must be 3-50 characters (letters, digits, dot, underscore or hyphen) and is
    /// unique regardless of casing. The password must be 8-128 characters and contain at least
    /// one letter and one digit. No tokens are issued: the caller must log in afterwards.
    /// </remarks>
    /// <response code="201">The account was created.</response>
    /// <response code="400">The payload failed validation.</response>
    /// <response code="409">The username is already taken.</response>
    /// <response code="429">Too many registration attempts; retry later.</response>
    [HttpPost("register")]
    [AllowAnonymous]
    [ServiceFilter(typeof(ValidationFilter))]
    [ProducesResponseType(typeof(UserResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status409Conflict)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Register([FromBody] RegisterRequest request, CancellationToken cancellationToken)
    {
        var user = await _authService.RegisterAsync(request, cancellationToken);
        return StatusCode(StatusCodes.Status201Created, user);
    }

    /// <summary>Authenticates a user and issues an access/refresh token pair.</summary>
    /// <remarks>
    /// An unknown username and a wrong password return exactly the same 401 body so the
    /// endpoint cannot be used to enumerate accounts.
    /// </remarks>
    /// <response code="200">Credentials accepted; tokens issued.</response>
    /// <response code="400">The payload failed validation.</response>
    /// <response code="401">Invalid credentials.</response>
    /// <response code="429">Too many login attempts; retry later.</response>
    [HttpPost("login")]
    [AllowAnonymous]
    [ServiceFilter(typeof(ValidationFilter))]
    [ProducesResponseType(typeof(TokenResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Login([FromBody] LoginRequest request, CancellationToken cancellationToken)
    {
        var tokens = await _authService.LoginAsync(request, cancellationToken);
        return Ok(tokens);
    }

    /// <summary>Exchanges a refresh token for a new access/refresh token pair.</summary>
    /// <remarks>
    /// Refresh tokens are single-use. Presenting a token that has already been rotated is
    /// treated as replay and revokes every refresh token belonging to that user.
    /// </remarks>
    /// <response code="200">The refresh token was rotated.</response>
    /// <response code="400">The payload failed validation.</response>
    /// <response code="401">The refresh token is unknown, expired or revoked.</response>
    /// <response code="429">Too many requests; retry later.</response>
    [HttpPost("refresh")]
    [AllowAnonymous]
    [ServiceFilter(typeof(ValidationFilter))]
    [ProducesResponseType(typeof(TokenResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status429TooManyRequests)]
    public async Task<IActionResult> Refresh([FromBody] RefreshTokenRequest request, CancellationToken cancellationToken)
    {
        var tokens = await _authService.RefreshAsync(request, cancellationToken);
        return Ok(tokens);
    }

    /// <summary>Revokes the supplied refresh token.</summary>
    /// <remarks>Idempotent: repeating the call, or sending an unknown token, still returns 204.</remarks>
    /// <response code="204">The token is (now) revoked.</response>
    /// <response code="400">The payload failed validation.</response>
    [HttpPost("logout")]
    [AllowAnonymous]
    [ServiceFilter(typeof(ValidationFilter))]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(typeof(ProblemDetails), StatusCodes.Status400BadRequest)]
    public async Task<IActionResult> Logout([FromBody] RefreshTokenRequest request, CancellationToken cancellationToken)
    {
        await _authService.LogoutAsync(request, cancellationToken);
        return NoContent();
    }
}
