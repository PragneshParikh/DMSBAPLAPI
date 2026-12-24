using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using DMS_BAPL_Data.Services.DealerChallan;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DMS_BAPL_Api.Controllers;

[ApiController]
[Authorize]
[Route("api/dc-info")]
public sealed class DealerChallanController(IDealerChallanService service) : ControllerBase
{
    [HttpGet("dealers")]
    [ProducesResponseType(typeof(IReadOnlyList<DcInfoDealerOptionDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<DcInfoDealerOptionDto>>> GetDealers(
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();
        try
        {
            return Ok(await service.GetDealersAsync(userId, cancellationToken));
        }
        catch (DcInfoForbiddenException)
        {
            return Forbid();
        }
    }

    [HttpGet("chassis")]
    [ProducesResponseType(typeof(IReadOnlyList<DcInfoChassisOptionDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<DcInfoChassisOptionDto>>> GetChassis(
        [FromQuery, Required] string dealerCode,
        [FromQuery] string? search,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();
        try
        {
            return Ok(await service.GetChassisAsync(userId, dealerCode, search, cancellationToken));
        }
        catch (DcInfoForbiddenException)
        {
            return Forbid();
        }
        catch (DcInfoValidationException exception)
        {
            return BadRequest(new ProblemDetails { Title = "Invalid chassis filter", Detail = exception.Message });
        }
    }

    [HttpGet("vehicle")]
    [ProducesResponseType(typeof(DcInfoVehicleDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<DcInfoVehicleDto>> GetVehicle(
        [FromQuery, Required] string dealerCode,
        [FromQuery, Required] string chassisNo,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();
        try
        {
            return Ok(await service.GetVehicleAsync(userId, dealerCode, chassisNo, cancellationToken));
        }
        catch (DcInfoForbiddenException)
        {
            return Forbid();
        }
        catch (DcInfoValidationException exception)
        {
            return BadRequest(new ProblemDetails { Title = "Invalid vehicle lookup", Detail = exception.Message });
        }
        catch (DcInfoNotFoundException exception)
        {
            return NotFound(new ProblemDetails { Title = "Vehicle not found", Detail = exception.Message });
        }
    }

    [HttpGet("parts")]
    [ProducesResponseType(typeof(IReadOnlyList<DcInfoPartOptionDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<DcInfoPartOptionDto>>> SearchParts(
        [FromQuery] string? search,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();
        try
        {
            return Ok(await service.SearchPartsAsync(userId, search, cancellationToken));
        }
        catch (DcInfoForbiddenException)
        {
            return Forbid();
        }
        catch (DcInfoValidationException exception)
        {
            return BadRequest(new ProblemDetails { Title = "Invalid part search", Detail = exception.Message });
        }
    }

    [HttpGet("super-admin-assignees")]
    [ProducesResponseType(typeof(IReadOnlyList<DcInfoSuperAdminOptionDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<DcInfoSuperAdminOptionDto>>> GetSuperAdminAssignees(
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();
        try
        {
            return Ok(await service.GetSuperAdminOptionsAsync(userId, cancellationToken));
        }
        catch (DcInfoForbiddenException)
        {
            return Forbid();
        }
    }

    [HttpPost("requests")]
    [ProducesResponseType(typeof(DcInfoRequestDto), StatusCodes.Status201Created)]
    public async Task<ActionResult<DcInfoRequestDto>> CreateRequest(
        [FromBody] CreateDcInfoRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();
        try
        {
            var result = await service.CreateAsync(userId, request, cancellationToken);
            return CreatedAtAction(nameof(GetRequest), new { id = result.Id }, result);
        }
        catch (DcInfoForbiddenException)
        {
            return Forbid();
        }
        catch (DcInfoValidationException exception)
        {
            return BadRequest(new ProblemDetails { Title = "Invalid DC Info request", Detail = exception.Message });
        }
        catch (DcInfoNotFoundException exception)
        {
            return NotFound(new ProblemDetails { Title = "DC Info data not found", Detail = exception.Message });
        }
    }

    [HttpPut("requests/{id:int}")]
    [ProducesResponseType(typeof(DcInfoRequestDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<DcInfoRequestDto>> UpdateRequest(
        int id,
        [FromBody] CreateDcInfoRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();
        try
        {
            var result = await service.UpdateAsync(id, userId, request, cancellationToken);
            if (result == DcInfoRequestActionResult.NotFound)
                return NotFound(new ProblemDetails { Title = "DC Info request not found" });
            if (result == DcInfoRequestActionResult.Forbidden)
                return Forbid();
            if (result == DcInfoRequestActionResult.Conflict)
                return Conflict(new ProblemDetails
                {
                    Title = "Submitted requests are locked for TSM edits",
                    Detail = "Contact the assigned SuperAdmin if part details need to be changed."
                });

            var updated = await service.GetRequestAsync(id, userId, cancellationToken);
            return updated is null ? NotFound() : Ok(updated);
        }
        catch (DcInfoForbiddenException)
        {
            return Forbid();
        }
        catch (DcInfoValidationException exception)
        {
            return BadRequest(new ProblemDetails { Title = "Invalid DC Info request", Detail = exception.Message });
        }
        catch (DcInfoNotFoundException exception)
        {
            return NotFound(new ProblemDetails { Title = "DC Info data not found", Detail = exception.Message });
        }
    }

    [HttpDelete("requests/{id:int}")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<IActionResult> CancelRequest(
        int id,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();
        var result = await service.CancelAsync(id, userId, cancellationToken);
        return result switch
        {
            DcInfoRequestActionResult.Updated => NoContent(),
            DcInfoRequestActionResult.NotFound => NotFound(
                new ProblemDetails { Title = "DC Info request not found" }),
            DcInfoRequestActionResult.Forbidden => Forbid(),
            DcInfoRequestActionResult.Conflict => Conflict(new ProblemDetails
            {
                Title = "Submitted requests cannot be cancelled by the TSM",
                Detail = "Contact the assigned SuperAdmin to request changes."
            }),
            _ => throw new InvalidOperationException("Unsupported DC Info request action result.")
        };
    }

    [HttpPut("requests/{id:int}/super-admin-review")]
    [ProducesResponseType(typeof(DcInfoRequestDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<DcInfoRequestDto>> ReviewRequest(
        int id,
        [FromBody] DcInfoSuperAdminReviewRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();
        try
        {
            var result = await service.ReviewRequestAsync(id, userId, request, cancellationToken);
            if (result != DcInfoRequestActionResult.Updated)
                return ActionError(result, "SuperAdmin review");
            var updated = await service.GetRequestAsync(id, userId, cancellationToken);
            return updated is null ? NotFound() : Ok(updated);
        }
        catch (DcInfoForbiddenException)
        {
            return Forbid();
        }
        catch (DcInfoValidationException exception)
        {
            return BadRequest(new ProblemDetails { Title = "Invalid DC Info review", Detail = exception.Message });
        }
    }

    [HttpPost("requests/{id:int}/forward-to-general-manager")]
    [ProducesResponseType(typeof(DcInfoRequestDto), StatusCodes.Status200OK)]
    public async Task<ActionResult<DcInfoRequestDto>> ForwardToGeneralManager(
        int id,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();
        try
        {
            var result = await service.ForwardRequestToGeneralManagerAsync(id, userId, cancellationToken);
            if (result != DcInfoRequestActionResult.Updated)
                return ActionError(result, "Forward request");
            var updated = await service.GetRequestAsync(id, userId, cancellationToken);
            return updated is null ? NotFound() : Ok(updated);
        }
        catch (DcInfoForbiddenException)
        {
            return Forbid();
        }
    }

    [HttpDelete("requests/{id:int}/super-admin")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DeleteRequestBySuperAdmin(
        int id,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();
        try
        {
            var result = await service.DeleteRequestBySuperAdminAsync(id, userId, cancellationToken);
            return result switch
            {
                DcInfoRequestActionResult.Updated => NoContent(),
                DcInfoRequestActionResult.NotFound => NotFound(
                    new ProblemDetails { Title = "DC Info request not found" }),
                DcInfoRequestActionResult.Forbidden => Forbid(),
                DcInfoRequestActionResult.Conflict => Conflict(
                    new ProblemDetails { Title = "Only requests awaiting SuperAdmin review can be deleted" }),
                _ => throw new InvalidOperationException("Unsupported DC Info request action result.")
            };
        }
        catch (DcInfoForbiddenException)
        {
            return Forbid();
        }
    }

    [HttpGet("requests/mine")]
    [ProducesResponseType(typeof(IReadOnlyList<DcInfoRequestDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<DcInfoRequestDto>>> GetMyRequests(
        [FromQuery] DateOnly? fromDate,
        [FromQuery] DateOnly? toDate,
        [FromQuery] string? status,
        [FromQuery] string? search,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();
        try
        {
            return Ok(await service.GetMyRequestsAsync(
                userId, fromDate, toDate, status, search, cancellationToken));
        }
        catch (DcInfoValidationException exception)
        {
            return BadRequest(new ProblemDetails { Title = "Invalid request filters", Detail = exception.Message });
        }
    }

    [HttpGet("approvals")]
    [ProducesResponseType(typeof(IReadOnlyList<DcInfoRequestDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<DcInfoRequestDto>>> GetApprovals(
        [FromQuery] DateOnly? fromDate,
        [FromQuery] DateOnly? toDate,
        [FromQuery] string? status,
        [FromQuery] string? search,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();
        try
        {
            return Ok(await service.GetApprovalRequestsAsync(
                userId, fromDate, toDate, status, search, cancellationToken));
        }
        catch (DcInfoForbiddenException)
        {
            return Forbid();
        }
        catch (DcInfoValidationException exception)
        {
            return BadRequest(new ProblemDetails { Title = "Invalid approval filters", Detail = exception.Message });
        }
    }

    [HttpGet("requests/{id:int}")]
    [ProducesResponseType(typeof(DcInfoRequestDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<DcInfoRequestDto>> GetRequest(
        int id,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();
        try
        {
            var request = await service.GetRequestAsync(id, userId, cancellationToken);
            return request is null
                ? NotFound(new ProblemDetails { Title = "DC Info request not found" })
                : Ok(request);
        }
        catch (DcInfoForbiddenException)
        {
            return Forbid();
        }
    }

    [HttpPost("requests/{id:int}/change-requests")]
    [ProducesResponseType(typeof(DcInfoRequestDto), StatusCodes.Status201Created)]
    public async Task<ActionResult<DcInfoRequestDto>> CreateChangeRequest(
        int id,
        [FromBody] CreateDcInfoChangeRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();
        try
        {
            var result = await service.CreateChangeRequestAsync(id, userId, request, cancellationToken);
            if (result != DcInfoRequestActionResult.Updated)
                return ActionError(result, "Create change request");
            var updated = await service.GetRequestAsync(id, userId, cancellationToken);
            return updated is null
                ? NotFound(new ProblemDetails { Title = "DC Info request not found" })
                : CreatedAtAction(nameof(GetRequest), new { id }, updated);
        }
        catch (DcInfoForbiddenException)
        {
            return Forbid();
        }
        catch (DcInfoValidationException exception)
        {
            return BadRequest(new ProblemDetails
            {
                Title = "Invalid DC Info change request",
                Detail = exception.Message
            });
        }
    }

    [HttpGet("change-requests")]
    [ProducesResponseType(typeof(IReadOnlyList<DcInfoChangeRequestDto>), StatusCodes.Status200OK)]
    public async Task<ActionResult<IReadOnlyList<DcInfoChangeRequestDto>>> GetChangeRequests(
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();
        try
        {
            return Ok(await service.GetChangeRequestsAsync(userId, cancellationToken));
        }
        catch (DcInfoForbiddenException)
        {
            return Forbid();
        }
    }

    [HttpPut("change-requests/{id:int}/decision")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    public async Task<IActionResult> DecideChangeRequest(
        int id,
        [FromBody] DcInfoChangeRequestDecision request,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();
        try
        {
            var result = await service.DecideChangeRequestAsync(id, userId, request, cancellationToken);
            return result switch
            {
                DcInfoRequestActionResult.Updated => NoContent(),
                DcInfoRequestActionResult.NotFound => NotFound(
                    new ProblemDetails { Title = "DC Info change request not found" }),
                DcInfoRequestActionResult.Forbidden => Forbid(),
                DcInfoRequestActionResult.Conflict => Conflict(
                    new ProblemDetails { Title = "The change request cannot be processed in its current state" }),
                _ => throw new InvalidOperationException("Unsupported DC Info change request result.")
            };
        }
        catch (DcInfoForbiddenException)
        {
            return Forbid();
        }
        catch (DcInfoValidationException exception)
        {
            return BadRequest(new ProblemDetails
            {
                Title = "Invalid DC Info change decision",
                Detail = exception.Message
            });
        }
    }

    [HttpPut("approvals/{id:int}")]
    [ProducesResponseType(typeof(DcInfoRequestDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    [ProducesResponseType(StatusCodes.Status409Conflict)]
    public async Task<ActionResult<DcInfoRequestDto>> Decide(
        int id,
        [FromBody] DcInfoDecisionRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetUserId(out var userId))
            return Unauthorized();
        try
        {
            var result = await service.DecideAsync(id, userId, request.Status, request.Remarks, cancellationToken);
            if (result == DcInfoDecisionResult.NotFound)
                return NotFound(new ProblemDetails { Title = "DC Info request not found" });
            if (result == DcInfoDecisionResult.Forbidden)
                return Forbid();
            if (result == DcInfoDecisionResult.Conflict)
                return Conflict(new ProblemDetails { Title = "Approval already processed or assigned to another user" });

            var updated = await service.GetRequestAsync(id, userId, cancellationToken);
            return updated is null ? NotFound() : Ok(updated);
        }
        catch (DcInfoForbiddenException)
        {
            return Forbid();
        }
        catch (DcInfoValidationException exception)
        {
            return BadRequest(new ProblemDetails { Title = "Invalid approval decision", Detail = exception.Message });
        }
    }

    private bool TryGetUserId(out string userId)
    {
        userId = User.FindFirstValue(ClaimTypes.NameIdentifier) ??
                 User.FindFirstValue("sub") ??
                 string.Empty;
        return !string.IsNullOrWhiteSpace(userId);
    }

    private ActionResult ActionError(DcInfoRequestActionResult result, string action) =>
        result switch
        {
            DcInfoRequestActionResult.NotFound => NotFound(
                new ProblemDetails { Title = "DC Info request not found" }),
            DcInfoRequestActionResult.Forbidden => Forbid(),
            DcInfoRequestActionResult.Conflict => Conflict(
                new ProblemDetails { Title = $"{action} is not available in the current request status" }),
            _ => throw new InvalidOperationException("Unsupported DC Info request action result.")
        };
}
