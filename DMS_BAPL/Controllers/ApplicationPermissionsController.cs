using DMS_BAPL_Data.Services.ApplicationPermissions;
using DMS_BAPL_Utils.Helpers;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DMS_BAPL_Api.Controllers;

[ApiController]
[Authorize]
[Route("api/application-permissions")]
public sealed class ApplicationPermissionsController(
    IApplicationPermissionService service) : ControllerBase
{
    [HttpPost]
    [ProducesResponseType(typeof(ApplicationPermissionDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<ApplicationPermissionDto>> Create(
        [FromBody] CreateApplicationPermissionRequest request,
        CancellationToken cancellationToken)
    {
        try
        {
            var userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
            if (string.IsNullOrWhiteSpace(userId))
                return Unauthorized();
            var displayName = User.Identity?.Name ?? userId;
            var result = await service.CreateAsync(
                userId,
                displayName,
                User.FindFirst("LocationRoleId")?.Value,
                request,
                cancellationToken);
            return CreatedAtAction(nameof(GetById), new { requestId = result.Id }, result);
        }
        catch (InvalidOperationException exception)
        {
            return BadRequest(new ProblemDetails
            {
                Title = "Invalid permission request",
                Detail = exception.Message
            });
        }
    }

    [HttpGet("{requestId:guid}")]
    [ProducesResponseType(typeof(ApplicationPermissionDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ApplicationPermissionDto>> GetById(
        Guid requestId,
        CancellationToken cancellationToken)
    {
        var userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
        if (string.IsNullOrWhiteSpace(userId))
            return Unauthorized();
        var result = await service.GetByIdAsync(
            requestId,
            userId,
            User.IsInRole("SuperAdmin"),
            cancellationToken);
        return result is null ? NotFound() : Ok(result);
    }

    [HttpGet("my")]
    [ProducesResponseType(typeof(IReadOnlyList<ApplicationPermissionDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<ApplicationPermissionDto>>> GetMy(
        CancellationToken cancellationToken)
    {
        var userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
        if (string.IsNullOrWhiteSpace(userId))
            return Unauthorized();
        return Ok(await service.GetMyRequestsAsync(userId, cancellationToken));
    }

    [HttpGet("options")]
    [ProducesResponseType(typeof(IReadOnlyList<ApplicationPermissionOption>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<ApplicationPermissionOption>>> GetOptions(
        CancellationToken cancellationToken)
    {
        var userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
        if (string.IsNullOrWhiteSpace(userId))
            return Unauthorized();
        try
        {
            return Ok(await service.GetOptionsAsync(
                userId,
                User.FindFirst("LocationRoleId")?.Value,
                cancellationToken));
        }
        catch (InvalidOperationException exception)
        {
            return BadRequest(new ProblemDetails
            {
                Title = "Permission options unavailable",
                Detail = exception.Message
            });
        }
    }

    [HttpGet("inbox")]
    [ProducesResponseType(typeof(IReadOnlyList<ApplicationPermissionDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<ApplicationPermissionDto>>> GetInbox(
        CancellationToken cancellationToken)
    {
        var userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
        if (string.IsNullOrWhiteSpace(userId))
            return Unauthorized();
        var isSuperAdmin = User.IsInRole("SuperAdmin");
        return Ok(await service.GetInboxAsync(userId, isSuperAdmin, cancellationToken));
    }

    [HttpPost("{requestId:guid}/decision")]
    [ProducesResponseType(typeof(ApplicationPermissionDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<ApplicationPermissionDto>> Decide(
        Guid requestId,
        [FromBody] DecideApplicationPermissionRequest request,
        CancellationToken cancellationToken)
    {
        var userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
        if (string.IsNullOrWhiteSpace(userId))
            return Unauthorized();
        try
        {
            var result = await service.DecideAsync(
                requestId,
                userId,
                User.Identity?.Name ?? userId,
                User.IsInRole("SuperAdmin"),
                request,
                cancellationToken);
            return result is null ? NotFound() : Ok(result);
        }
        catch (InvalidOperationException exception)
        {
            return BadRequest(new ProblemDetails
            {
                Title = "Permission decision failed",
                Detail = exception.Message
            });
        }
    }
}
