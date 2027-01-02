using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using DMS_BAPL_Data.Services.SupportTickets;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace DMS_BAPL_Api.Controllers;

[ApiController]
[Authorize]
[Route("api/supporttickets")]
public sealed class SupportTicketsController(
    ISupportTicketService supportTicketService) : ControllerBase
{
    [HttpGet("lookups")]
    [ProducesResponseType(typeof(SupportTicketLookupsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<SupportTicketLookupsDto>> GetLookups(CancellationToken cancellationToken)
    {
        if (!TryGetCaller(out var caller))
            return Unauthorized();
        try
        {
            return Ok(await supportTicketService.GetLookupsAsync(
                caller.UserId, caller.IsAdmin, caller.IsEmployee, caller.TicketDealerCode, cancellationToken));
        }
        catch (SupportTicketValidationException exception)
        {
            return BadRequest(new ProblemDetails { Title = "Invalid ticket identity", Detail = exception.Message });
        }
        catch (KeyNotFoundException exception)
        {
            return NotFound(new ProblemDetails { Title = "Dealer not found", Detail = exception.Message });
        }
    }

    [HttpGet("dealer-options")]
    [ProducesResponseType(typeof(IReadOnlyList<SupportTicketDealerOptionDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<IReadOnlyList<SupportTicketDealerOptionDto>>> GetDealerOptions(
        CancellationToken cancellationToken)
    {
        if (!TryGetCaller(out var caller))
            return Unauthorized();
        if (!caller.IsAdmin && !caller.IsEmployee)
            return Forbid();

        return Ok(await supportTicketService.GetDealerOptionsAsync(
            caller.UserId, caller.IsAdmin, cancellationToken));
    }

    [HttpGet("dc-info/dealers")]
    [ProducesResponseType(typeof(IReadOnlyList<SupportTicketDealerOptionDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<IReadOnlyList<SupportTicketDealerOptionDto>>> GetDealerChallanDealers(
        CancellationToken cancellationToken)
    {
        if (!TryGetCaller(out var caller))
            return Unauthorized();
        try
        {
            return Ok(await supportTicketService.GetDealerChallanDealersAsync(
                caller.UserId, caller.IsAdmin, cancellationToken));
        }
        catch (SupportTicketValidationException exception)
        {
            return BadRequest(new ProblemDetails { Title = "Invalid DC Info access", Detail = exception.Message });
        }
    }

    [HttpGet("dc-info/chassis")]
    [ProducesResponseType(typeof(IReadOnlyList<DealerChallanChassisDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<IReadOnlyList<DealerChallanChassisDto>>> GetDealerChallanChassis(
        [FromQuery, Required] string dealerCode,
        [FromQuery] string? search,
        CancellationToken cancellationToken)
    {
        if (!TryGetCaller(out var caller))
            return Unauthorized();
        try
        {
            return Ok(await supportTicketService.GetDealerChallanChassisAsync(
                caller.UserId, caller.IsAdmin, dealerCode, search, cancellationToken));
        }
        catch (SupportTicketValidationException exception)
        {
            return BadRequest(new ProblemDetails { Title = "Invalid chassis filter", Detail = exception.Message });
        }
    }

    [HttpGet("dc-info/parts")]
    [ProducesResponseType(typeof(IReadOnlyList<DealerChallanPartOptionDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    public async Task<ActionResult<IReadOnlyList<DealerChallanPartOptionDto>>> SearchDealerChallanParts(
        [FromQuery, Required] string search,
        CancellationToken cancellationToken)
    {
        if (!TryGetCaller(out var caller))
            return Unauthorized();
        try
        {
            return Ok(await supportTicketService.SearchDealerChallanPartsAsync(
                caller.UserId, caller.IsAdmin, search, cancellationToken));
        }
        catch (SupportTicketValidationException exception)
        {
            return BadRequest(new ProblemDetails { Title = "Invalid part search", Detail = exception.Message });
        }
    }

    [HttpGet("dc-info/vehicle")]
    [ProducesResponseType(typeof(DealerChallanVehicleDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<DealerChallanVehicleDto>> GetDealerChallanVehicle(
        [FromQuery, Required] string dealerCode,
        [FromQuery, Required] string chassisNo,
        CancellationToken cancellationToken)
    {
        if (!TryGetCaller(out var caller))
            return Unauthorized();
        try
        {
            var vehicle = await supportTicketService.GetDealerChallanVehicleAsync(
                caller.UserId, caller.IsAdmin, dealerCode, chassisNo, cancellationToken);
            return vehicle is null
                ? NotFound(new ProblemDetails
                {
                    Title = "Vehicle not found",
                    Detail = $"No vehicle record was found for chassis '{chassisNo.Trim()}' under dealer '{dealerCode.Trim()}'."
                })
                : Ok(vehicle);
        }
        catch (SupportTicketValidationException exception)
        {
            return BadRequest(new ProblemDetails { Title = "Invalid vehicle lookup", Detail = exception.Message });
        }
    }

    [HttpPost("dc-info")]
    [ProducesResponseType(StatusCodes.Status410Gone)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public IActionResult CreateDealerChallan()
    {
        if (!TryGetCaller(out var caller))
            return Unauthorized();
        return StatusCode(StatusCodes.Status410Gone, new ProblemDetails
        {
            Status = StatusCodes.Status410Gone,
            Title = "DC Info submission moved",
            Detail = "Submit DC Info requests through /api/dc-info/requests. New DC Info requests are no longer created as Support Tickets."
        });
    }

    [HttpGet("categories")]
    [ProducesResponseType(typeof(IReadOnlyList<SupportTicketCategoryMasterDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<IReadOnlyList<SupportTicketCategoryMasterDto>>> GetCategoryMaster(
        CancellationToken cancellationToken)
    {
        if (!TryGetCaller(out var caller))
            return Unauthorized();
        if (!caller.IsAdmin)
            return Forbid();
        return Ok(await supportTicketService.GetCategoryMasterAsync(cancellationToken));
    }

    [HttpGet("categories/{categoryId:int}")]
    [ProducesResponseType(typeof(SupportTicketCategoryMasterDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<SupportTicketCategoryMasterDto>> GetCategoryMasterById(
        int categoryId,
        CancellationToken cancellationToken)
    {
        if (!TryGetCaller(out var caller))
            return Unauthorized();
        if (!caller.IsAdmin)
            return Forbid();
        var category = await supportTicketService.GetCategoryMasterByIdAsync(categoryId, cancellationToken);
        return category is null ? NotFound() : Ok(category);
    }

    [HttpPost("categories")]
    [ProducesResponseType(typeof(SupportTicketCategoryMasterDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<SupportTicketCategoryMasterDto>> CreateCategory(
        [FromBody] CreateSupportTicketCategoryRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetCaller(out var caller))
            return Unauthorized();
        if (!caller.IsAdmin)
            return Forbid();
        try
        {
            var category = await supportTicketService.CreateCategoryAsync(
                request.Name, request.IsActive, cancellationToken);
            return CreatedAtAction(
                nameof(GetCategoryMasterById),
                new { categoryId = category.Id },
                category);
        }
        catch (SupportTicketValidationException exception)
        {
            return BadRequest(new ProblemDetails { Title = "Invalid category", Detail = exception.Message });
        }
    }

    [HttpPut("categories/{categoryId:int}")]
    [ProducesResponseType(typeof(SupportTicketCategoryMasterDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<SupportTicketCategoryMasterDto>> UpdateCategory(
        int categoryId,
        [FromBody] UpdateSupportTicketCategoryRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetCaller(out var caller))
            return Unauthorized();
        if (!caller.IsAdmin)
            return Forbid();
        try
        {
            var category = await supportTicketService.UpdateCategoryAsync(
                categoryId, request.Name, request.IsActive, cancellationToken);
            return category is null ? NotFound() : Ok(category);
        }
        catch (SupportTicketValidationException exception)
        {
            return BadRequest(new ProblemDetails { Title = "Invalid category", Detail = exception.Message });
        }
    }

    [HttpPost("categories/{categoryId:int}/subcategories")]
    [ProducesResponseType(typeof(SupportTicketCategoryMasterDto), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<SupportTicketCategoryMasterDto>> CreateSubcategory(
        int categoryId,
        [FromBody] CreateSupportTicketSubcategoryRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetCaller(out var caller))
            return Unauthorized();
        if (!caller.IsAdmin)
            return Forbid();
        try
        {
            var category = await supportTicketService.CreateSubcategoryAsync(
                categoryId, request.Name, request.TeamName, request.IsActive, cancellationToken);
            return CreatedAtAction(
                nameof(GetCategoryMasterById),
                new { categoryId },
                category);
        }
        catch (SupportTicketValidationException exception)
        {
            return BadRequest(new ProblemDetails { Title = "Invalid subcategory", Detail = exception.Message });
        }
    }

    [HttpPut("subcategories/{id:int}")]
    [ProducesResponseType(typeof(SupportTicketCategoryMasterDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<SupportTicketCategoryMasterDto>> UpdateSubcategory(
        int id,
        [FromBody] UpdateSupportTicketSubcategoryRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetCaller(out var caller))
            return Unauthorized();
        if (!caller.IsAdmin)
            return Forbid();
        try
        {
            var category = await supportTicketService.UpdateSubcategoryAsync(
                id, request.Name, request.TeamName, request.IsActive, cancellationToken);
            return category is null ? NotFound() : Ok(category);
        }
        catch (SupportTicketValidationException exception)
        {
            return BadRequest(new ProblemDetails { Title = "Invalid subcategory", Detail = exception.Message });
        }
    }

    [HttpPost]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(55L * 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = 55L * 1024 * 1024)]
    [ProducesResponseType(typeof(CreateSupportTicketResponse), StatusCodes.Status201Created)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<CreateSupportTicketResponse>> Create(
        [FromForm] CreateSupportTicketForm form,
        CancellationToken cancellationToken)
    {
        if (!TryGetCaller(out var caller))
            return Unauthorized();
        if (caller.IsAdmin)
            return BadRequest(new ProblemDetails
            {
                Title = "Dealer ticket creation required",
                Detail = "Support tickets must be created with a dealer account."
            });
        if (string.IsNullOrWhiteSpace(caller.DealerCode))
            return Forbid();

        try
        {
            if (form.Files.Count > 10)
                return BadRequest(new ProblemDetails
                {
                    Title = "Too many attachments",
                    Detail = "A ticket can include at most 10 attachments."
                });
            var uploads = new List<SupportTicketUpload>(form.Files.Count);
            long totalBytes = 0;
            foreach (var file in form.Files)
            {
                if (file.Length > 25L * 1024 * 1024)
                    return BadRequest(new ProblemDetails
                    {
                        Title = "Attachment too large",
                        Detail = "Each attachment must be 25 MB or smaller."
                    });
                totalBytes += file.Length;
                if (totalBytes > 50L * 1024 * 1024)
                    return BadRequest(new ProblemDetails
                    {
                        Title = "Attachments too large",
                        Detail = "The combined attachment size cannot exceed 50 MB."
                    });
                await using var memory = new MemoryStream((int)Math.Min(file.Length, int.MaxValue));
                await file.CopyToAsync(memory, cancellationToken);
                uploads.Add(new SupportTicketUpload(file.FileName, file.ContentType, memory.ToArray()));
            }

            var command = new CreateSupportTicketCommand(
                form.Category,
                form.Subcategory,
                form.TeamName,
                form.Priority,
                form.ContactPersonName,
                form.ContactPersonMobile,
                form.LocationCode,
                form.Remarks ?? string.Empty);
            var result = await supportTicketService.CreateAsync(
                caller.UserId,
                caller.DisplayName,
                caller.DealerCode,
                command,
                uploads,
                cancellationToken);
            return CreatedAtAction(nameof(GetById), new { id = result.Ticket.Id }, result);
        }
        catch (SupportTicketValidationException exception)
        {
            return BadRequest(new ProblemDetails { Title = "Invalid ticket", Detail = exception.Message });
        }
    }

    [HttpGet]
    [ProducesResponseType(typeof(SupportTicketPageDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<SupportTicketPageDto>> GetPage(
        [FromQuery] string? dealerCode,
        [FromQuery] string? status,
        [FromQuery] DateOnly? fromDate,
        [FromQuery] DateOnly? toDate,
        [FromQuery] string? search,
        [FromQuery] string? subcategory,
        [FromQuery] int page = 1,
        [FromQuery] int pageSize = 25,
        CancellationToken cancellationToken = default)
    {
        if (!TryGetCaller(out var caller))
            return Unauthorized();
        try
        {
            return Ok(await supportTicketService.GetPageAsync(
                caller.UserId,
                caller.IsAdmin,
                caller.IsEmployee,
                caller.TicketDealerCode,
                dealerCode,
                status,
                fromDate,
                toDate,
                search,
                subcategory,
                page,
                pageSize,
                cancellationToken));
        }
        catch (SupportTicketValidationException exception)
        {
            return BadRequest(new ProblemDetails { Title = "Invalid ticket filter", Detail = exception.Message });
        }
    }

    [HttpGet("{id:guid}")]
    [ProducesResponseType(typeof(SupportTicketDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<SupportTicketDto>> GetById(Guid id, CancellationToken cancellationToken)
    {
        if (!TryGetCaller(out var caller))
            return Unauthorized();
        var ticket = await supportTicketService.GetByIdAsync(
            id, caller.UserId, caller.IsAdmin, caller.TicketDealerCode, cancellationToken);
        return ticket is null ? NotFound() : Ok(ticket);
    }

    [HttpPut("{id:guid}")]
    [ProducesResponseType(typeof(SupportTicketDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<SupportTicketDto>> UpdateDetails(
        Guid id,
        [FromBody] UpdateSupportTicketDetailsRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetCaller(out var caller))
            return Unauthorized();
        try
        {
            var ticket = await supportTicketService.UpdateDetailsAsync(
                id,
                request,
                caller.UserId,
                caller.DisplayName,
                caller.IsAdmin,
                caller.IsEmployee,
                caller.TicketDealerCode,
                cancellationToken);
            return ticket is null ? NotFound() : Ok(ticket);
        }
        catch (SupportTicketValidationException exception)
        {
            return BadRequest(new ProblemDetails { Title = "Invalid ticket update", Detail = exception.Message });
        }
    }

    [HttpGet("unread-count")]
    [ProducesResponseType(typeof(SupportTicketUnreadCountDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<SupportTicketUnreadCountDto>> GetUnreadCount(CancellationToken cancellationToken)
    {
        if (!TryGetCaller(out var caller))
            return Unauthorized();
        if (!caller.IsAdmin)
            return Forbid();
        return Ok(await supportTicketService.GetUnreadCountAsync(
            caller.UserId, caller.IsAdmin, cancellationToken));
    }

    [HttpGet("notifications")]
    [ProducesResponseType(typeof(IReadOnlyList<SupportTicketNotificationItemDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    public async Task<ActionResult<IReadOnlyList<SupportTicketNotificationItemDto>>> GetNotifications(
        CancellationToken cancellationToken)
    {
        if (!TryGetCaller(out var caller))
            return Unauthorized();

        return Ok(await supportTicketService.GetNotificationsAsync(
            caller.UserId,
            caller.IsAdmin,
            caller.IsEmployee,
            caller.TicketDealerCode,
            cancellationToken));
    }

    [HttpGet("{id:guid}/assignment-options")]
    [ProducesResponseType(typeof(SupportTicketAssignmentOptionsDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<SupportTicketAssignmentOptionsDto>> GetAssignmentOptions(
        Guid id,
        CancellationToken cancellationToken)
    {
        if (!TryGetCaller(out var caller))
            return Unauthorized();

        var options = await supportTicketService.GetAssignmentOptionsAsync(
            id, caller.UserId, caller.IsAdmin, caller.TicketDealerCode, cancellationToken);
        return options is null ? NotFound() : Ok(options);
    }

    [HttpGet("{id:guid}/activity-recipients")]
    [ProducesResponseType(typeof(IReadOnlyList<SupportTicketAssigneeDto>), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<IReadOnlyList<SupportTicketAssigneeDto>>> GetActivityRecipients(
        Guid id,
        [FromQuery] bool supportQuestion = false,
        CancellationToken cancellationToken = default)
    {
        if (!TryGetCaller(out var caller))
            return Unauthorized();
        try
        {
            var recipients = await supportTicketService.GetActivityRecipientsAsync(
                id,
                caller.UserId,
                caller.IsAdmin,
                supportQuestion,
                caller.TicketDealerCode,
                cancellationToken);
            return recipients is null ? NotFound() : Ok(recipients);
        }
        catch (SupportTicketValidationException exception)
        {
            return BadRequest(new ProblemDetails { Title = "Invalid activity recipients", Detail = exception.Message });
        }
    }

    [HttpPost("{id:guid}/activity")]
    [Consumes("multipart/form-data")]
    [RequestSizeLimit(55L * 1024 * 1024)]
    [RequestFormLimits(MultipartBodyLengthLimit = 55L * 1024 * 1024)]
    [ProducesResponseType(typeof(UpdateSupportTicketResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<UpdateSupportTicketResponse>> AddActivity(
        Guid id,
        [FromForm] string activityType,
        [FromForm] string message,
        [FromForm] List<string>? recipientUserIds,
        [FromForm] List<IFormFile>? files,
        CancellationToken cancellationToken)
    {
        if (!TryGetCaller(out var caller))
            return Unauthorized();
        try
        {
            files ??= [];
            recipientUserIds ??= [];
            if (files.Count > 10)
                return BadRequest(new ProblemDetails
                {
                    Title = "Too many attachments",
                    Detail = "A reply can include at most 10 attachments."
                });
            var uploads = new List<SupportTicketUpload>(files.Count);
            long totalBytes = 0;
            foreach (var file in files)
            {
                if (file.Length > 25L * 1024 * 1024)
                    return BadRequest(new ProblemDetails
                    {
                        Title = "Attachment too large",
                        Detail = "Each attachment must be 25 MB or smaller."
                    });
                totalBytes += file.Length;
                if (totalBytes > 50L * 1024 * 1024)
                    return BadRequest(new ProblemDetails
                    {
                        Title = "Attachments too large",
                        Detail = "The combined attachment size cannot exceed 50 MB."
                    });
                await using var memory = new MemoryStream((int)Math.Min(file.Length, int.MaxValue));
                await file.CopyToAsync(memory, cancellationToken);
                uploads.Add(new SupportTicketUpload(file.FileName, file.ContentType, memory.ToArray()));
            }

            var result = await supportTicketService.AddActivityAsync(
                id,
                activityType,
                message,
                recipientUserIds,
                uploads,
                caller.UserId,
                caller.DisplayName,
                caller.IsAdmin,
                caller.TicketDealerCode,
                cancellationToken);
            return result is null ? NotFound() : Ok(result);
        }
        catch (SupportTicketValidationException exception)
        {
            return BadRequest(new ProblemDetails { Title = "Invalid ticket update", Detail = exception.Message });
        }
    }

    [HttpGet("{id:guid}/attachments/{attachmentId:guid}")]
    [ProducesResponseType(StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> DownloadAttachment(
        Guid id,
        Guid attachmentId,
        CancellationToken cancellationToken)
    {
        if (!TryGetCaller(out var caller))
            return Unauthorized();
        var download = await supportTicketService.GetAttachmentAsync(
            id, attachmentId, caller.UserId, caller.IsAdmin, caller.TicketDealerCode, cancellationToken);
        if (download is null)
            return NotFound();
        return File(download.Content, download.ContentType, download.FileName, enableRangeProcessing: true);
    }

    [HttpPatch("{id:guid}/assignment")]
    [ProducesResponseType(typeof(UpdateSupportTicketResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<UpdateSupportTicketResponse>> Assign(
        Guid id,
        [FromBody] AssignSupportTicketRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetCaller(out var caller))
            return Unauthorized();
        try
        {
            var result = await supportTicketService.AssignAsync(
                id,
                request.UserId,
                caller.UserId,
                caller.DisplayName,
                caller.IsAdmin,
                caller.TicketDealerCode,
                cancellationToken);
            return result is null ? NotFound() : Ok(result);
        }
        catch (SupportTicketValidationException exception)
        {
            return BadRequest(new ProblemDetails { Title = "Invalid assignment", Detail = exception.Message });
        }
    }

    [HttpPost("{id:guid}/approval")]
    [ProducesResponseType(typeof(UpdateSupportTicketResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<UpdateSupportTicketResponse>> RequestApproval(
        Guid id,
        [FromBody] RequestSupportTicketApprovalRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetCaller(out var caller))
            return Unauthorized();
        try
        {
            var result = await supportTicketService.RequestApprovalAsync(
                id,
                request.Reason,
                caller.UserId,
                caller.DisplayName,
                caller.IsAdmin,
                caller.TicketDealerCode,
                cancellationToken);
            return result is null ? NotFound() : Ok(result);
        }
        catch (SupportTicketValidationException exception)
        {
            return BadRequest(new ProblemDetails { Title = "Invalid approval request", Detail = exception.Message });
        }
    }

    [HttpPatch("{id:guid}/approval")]
    [ProducesResponseType(typeof(UpdateSupportTicketResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<UpdateSupportTicketResponse>> DecideApproval(
        Guid id,
        [FromBody] DecideSupportTicketApprovalRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetCaller(out var caller))
            return Unauthorized();
        try
        {
            var result = await supportTicketService.DecideApprovalAsync(
                id,
                request.Decision,
                request.Note,
                request.AssignedUserId,
                caller.UserId,
                caller.DisplayName,
                caller.IsAdmin,
                caller.TicketDealerCode,
                cancellationToken);
            return result is null ? NotFound() : Ok(result);
        }
        catch (SupportTicketValidationException exception)
        {
            return BadRequest(new ProblemDetails { Title = "Invalid approval decision", Detail = exception.Message });
        }
    }

    [HttpPatch("{id:guid}/status")]
    [ProducesResponseType(typeof(UpdateSupportTicketResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<UpdateSupportTicketResponse>> UpdateStatus(
        Guid id,
        [FromBody] UpdateSupportTicketStatusRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetCaller(out var caller))
            return Unauthorized();
        try
        {
            var result = await supportTicketService.UpdateStatusAsync(
                id,
                request.Status,
                request.Note,
                caller.UserId,
                caller.DisplayName,
                caller.IsAdmin,
                caller.DealerCode,
                cancellationToken);
            return result is null ? NotFound() : Ok(result);
        }
        catch (SupportTicketValidationException exception)
        {
            return BadRequest(new ProblemDetails { Title = "Invalid status update", Detail = exception.Message });
        }
    }

    [HttpPost("{id:guid}/reopen")]
    [ProducesResponseType(typeof(UpdateSupportTicketResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<UpdateSupportTicketResponse>> RequestReopen(
        Guid id,
        [FromBody] ReopenSupportTicketRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetCaller(out var caller))
            return Unauthorized();
        if (caller.IsAdmin || caller.IsEmployee || string.IsNullOrWhiteSpace(caller.DealerCode))
            return Forbid();
        try
        {
            var result = await supportTicketService.RequestReopenAsync(
                id,
                request.Reason,
                caller.UserId,
                caller.DisplayName,
                caller.DealerCode,
                cancellationToken);
            return result is null ? NotFound() : Ok(result);
        }
        catch (SupportTicketValidationException exception)
        {
            return BadRequest(new ProblemDetails { Title = "Invalid reopen request", Detail = exception.Message });
        }
    }

    [HttpPost("{id:guid}/close")]
    [ProducesResponseType(typeof(UpdateSupportTicketResponse), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<ActionResult<UpdateSupportTicketResponse>> Close(
        Guid id,
        [FromBody] CloseSupportTicketRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetCaller(out var caller))
            return Unauthorized();
        if (caller.IsAdmin || caller.IsEmployee || User.IsInRole("Dealer") ||
            string.IsNullOrWhiteSpace(caller.DealerCode))
            return Forbid();
        try
        {
            var result = await supportTicketService.CloseAsync(
                id,
                request.Note,
                caller.UserId,
                caller.DisplayName,
                caller.DealerCode,
                cancellationToken);
            return result is null ? NotFound() : Ok(result);
        }
        catch (SupportTicketValidationException exception)
        {
            return BadRequest(new ProblemDetails { Title = "Invalid ticket closure", Detail = exception.Message });
        }
    }

    [HttpPost("{id:guid}/read")]
    [ProducesResponseType(StatusCodes.Status204NoContent)]
    [ProducesResponseType(StatusCodes.Status401Unauthorized)]
    [ProducesResponseType(StatusCodes.Status404NotFound)]
    public async Task<IActionResult> MarkRead(Guid id, CancellationToken cancellationToken)
    {
        if (!TryGetCaller(out var caller))
            return Unauthorized();
        var marked = await supportTicketService.MarkReadAsync(
            id, caller.UserId, caller.IsAdmin, caller.TicketDealerCode, cancellationToken);
        return marked ? NoContent() : NotFound();
    }

    [HttpGet("routing")]
    [ProducesResponseType(typeof(SupportTicketEmailRoutingDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<SupportTicketEmailRoutingDto>> GetRouting(CancellationToken cancellationToken)
    {
        if (!TryGetCaller(out var caller))
            return Unauthorized();
        if (!caller.IsAdmin)
            return Forbid();
        return Ok(await supportTicketService.GetRoutesAsync(cancellationToken));
    }

    [HttpPut("routing")]
    [ProducesResponseType(typeof(SupportTicketEmailRoutingDto), StatusCodes.Status200OK)]
    [ProducesResponseType(StatusCodes.Status400BadRequest)]
    [ProducesResponseType(StatusCodes.Status403Forbidden)]
    public async Task<ActionResult<SupportTicketEmailRoutingDto>> ReplaceRouting(
        [FromBody] UpdateSupportTicketRouteRequest request,
        CancellationToken cancellationToken)
    {
        if (!TryGetCaller(out var caller))
            return Unauthorized();
        if (!caller.IsAdmin)
            return Forbid();
        try
        {
            return Ok(await supportTicketService.ReplaceRouteAsync(
                request.Category,
                request.TeamName,
                request.RecipientEmails ?? Array.Empty<string>(),
                caller.UserId,
                cancellationToken));
        }
        catch (SupportTicketValidationException exception)
        {
            return BadRequest(new ProblemDetails { Title = "Invalid routing configuration", Detail = exception.Message });
        }
    }

    private bool TryGetCaller(out Caller caller)
    {
        var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrWhiteSpace(userId))
        {
            caller = default;
            return false;
        }

        var isAdmin = User.IsInRole("Admin") || User.IsInRole("SuperAdmin");
        caller = new Caller(
            userId,
            User.FindFirstValue("DealerCode")?.Trim(),
            isAdmin,
            User.IsInRole("Employee"),
            User.FindFirstValue(ClaimTypes.Email) ??
                User.FindFirstValue(ClaimTypes.Name) ??
                userId);
        return true;
    }

    private readonly record struct Caller(
        string UserId,
        string? DealerCode,
        bool IsAdmin,
        bool IsEmployee,
        string DisplayName)
    {
        public string? TicketDealerCode => IsEmployee && string.IsNullOrWhiteSpace(DealerCode)
            ? null
            : DealerCode;
    }
}

public sealed class CreateSupportTicketForm
{
    [Required, StringLength(40)]
    public string Category { get; set; } = string.Empty;

    [Required, StringLength(120)]
    public string Subcategory { get; set; } = string.Empty;

    [Required, StringLength(120)]
    public string TeamName { get; set; } = string.Empty;

    [Required, StringLength(20)]
    public string Priority { get; set; } = string.Empty;

    [Required, StringLength(150)]
    public string ContactPersonName { get; set; } = string.Empty;

    [Required, StringLength(50)]
    public string ContactPersonMobile { get; set; } = string.Empty;

    [StringLength(100)]
    public string? LocationCode { get; set; }

    [StringLength(250000)]
    public string? Remarks { get; set; }

    public List<IFormFile> Files { get; set; } = [];
}
