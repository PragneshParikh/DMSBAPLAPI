using DMS_BAPL_Data.Services.ServiceReminder;
using DMS_BAPL_Utils.Helpers;
using DMS_BAPL_Utils.ViewModels;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;

namespace DMS_BAPL_Api.Controllers;

/// <summary>Legacy service reminder archive and current DMS reminder reports.</summary>
[Route("api/service-reminders")]
[ApiController]
public sealed class ServiceReminderController : ControllerBase
{
    private const long MaxUploadSize = 100L * 1024 * 1024;
    private readonly IServiceReminderService _service;
    private readonly ILogger<ServiceReminderController> _logger;

    public ServiceReminderController(IServiceReminderService service, ILogger<ServiceReminderController> logger)
    {
        _service = service;
        _logger = logger;
    }

    /// <summary>Returns reminders from the imported legacy system, filtered by due date and optional chassis number.</summary>
    [HttpGet("old")]
    [ProducesResponseType(typeof(ServiceReminderPage), StatusCodes.Status200OK)]
    public Task<IActionResult> Old([FromQuery] ServiceReminderQuery query, CancellationToken cancellationToken) =>
        Run(async () =>
        {
            var scope = DealerScope(query.DealerCode);
            if (scope.Error != null) return scope.Error;
            return Ok(await _service.GetOldRemindersAsync(query, scope.DealerCode, cancellationToken));
        }, "Old service reminder report");

    /// <summary>Searches legacy chassis numbers available to the authenticated dealer scope.</summary>
    [HttpGet("old/chassis")]
    [ProducesResponseType(typeof(IReadOnlyList<string>), StatusCodes.Status200OK)]
    public Task<IActionResult> SearchOldChassis(
        [FromQuery] string term, [FromQuery] string? dealerCode, CancellationToken cancellationToken) =>
        Run(async () =>
        {
            var scope = DealerScope(dealerCode);
            if (scope.Error != null) return scope.Error;
            return Ok(await _service.SearchOldChassisAsync(term, scope.DealerCode, cancellationToken));
        }, "Old service reminder chassis search");

    /// <summary>Returns current DMS reminders, including a legacy due-date fallback for continuity.</summary>
    [HttpGet("new")]
    [ProducesResponseType(typeof(ServiceReminderPage), StatusCodes.Status200OK)]
    public Task<IActionResult> New([FromQuery] ServiceReminderQuery query, CancellationToken cancellationToken) =>
        Run(async () =>
        {
            var scope = DealerScope(query.DealerCode);
            if (scope.Error != null) return scope.Error;
            return Ok(await _service.GetNewRemindersAsync(query, scope.DealerCode, cancellationToken));
        }, "Service reminder report");

    /// <summary>Returns the legacy report's dealer options for Admin / SuperAdmin filters.</summary>
    [HttpGet("dealers")]
    public Task<IActionResult> Dealers(CancellationToken cancellationToken) =>
        Run(async () =>
        {
            if (!IsAuthenticated()) return Unauthorized();
            if (!GetUserInfoFromToken.GetUserGroup(HttpContext)) return Forbid();
            return Ok(await _service.GetDealersAsync(cancellationToken));
        }, "Service reminder dealers");

    /// <summary>Imports or refreshes legacy reminders from the provided Excel workbook.</summary>
    [HttpPost("legacy/import")]
    [RequestSizeLimit(MaxUploadSize)]
    [RequestFormLimits(MultipartBodyLengthLimit = MaxUploadSize)]
    [ProducesResponseType(typeof(ServiceReminderImportResult), StatusCodes.Status200OK)]
    public Task<IActionResult> ImportLegacy(IFormFile? file, CancellationToken cancellationToken) =>
        Run(async () =>
        {
            if (!IsAuthenticated()) return Unauthorized();
            if (!GetUserInfoFromToken.GetUserGroup(HttpContext)) return Forbid();
            if (file == null || file.Length == 0) return BadRequest(new { message = "Select the legacy service reminder workbook." });
            if (!string.Equals(Path.GetExtension(file.FileName), ".xlsx", StringComparison.OrdinalIgnoreCase))
                return BadRequest(new { message = "Only .xlsx workbooks are supported." });

            await using var stream = file.OpenReadStream();
            return Ok(await _service.ImportLegacyAsync(stream, cancellationToken));
        }, "Legacy service reminder import");

    private (string? DealerCode, IActionResult? Error) DealerScope(string? requestedDealerCode)
    {
        if (!IsAuthenticated()) return (null, Unauthorized());
        if (GetUserInfoFromToken.GetUserGroup(HttpContext)) return (requestedDealerCode, null);

        var allowed = GetUserInfoFromToken.GetAllowedDealerCodes(HttpContext);
        if (allowed.Count == 0)
            return (null, StatusCode(StatusCodes.Status403Forbidden,
                new { success = false, message = "No dealer is assigned to this account." }));
        return (string.Join(",", allowed), null);
    }

    private bool IsAuthenticated() => User?.Identity?.IsAuthenticated == true;

    private async Task<IActionResult> Run(Func<Task<IActionResult>> action, string operation)
    {
        try
        {
            return await action();
        }
        catch (ArgumentException ex)
        {
            return BadRequest(new { success = false, message = ex.Message });
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogWarning(ex, "{Operation} is unavailable", operation);
            return StatusCode(StatusCodes.Status503ServiceUnavailable,
                new { success = false, message = ex.Message });
        }
        catch (SqlException ex) when (
            ex.Number == 208 &&
            ex.Message.Contains("DMS_OldServiceReminder", StringComparison.OrdinalIgnoreCase))
        {
            _logger.LogError(ex, "{Operation} storage is not installed", operation);
            return StatusCode(StatusCodes.Status503ServiceUnavailable, new
            {
                success = false,
                message = "Service reminder storage is not installed. Apply 20261203_CreateServiceReminderStorage.sql and restart the API."
            });
        }
        catch (SqlException ex)
        {
            _logger.LogError(
                ex,
                "{Operation} failed with SQL error {SqlErrorNumber}, state {SqlErrorState}: {SqlErrorMessage}",
                operation,
                ex.Number,
                ex.State,
                ex.Message);
            return StatusCode(StatusCodes.Status500InternalServerError,
                new { success = false, message = $"{operation} failed. Check the API logs for details." });
        }
        catch (OperationCanceledException) when (cancellationTokenRequested())
        {
            return StatusCode(499);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "{Operation} failed", operation);
            return StatusCode(StatusCodes.Status500InternalServerError,
                new { success = false, message = $"{operation} failed. Check the API logs for details." });
        }

        bool cancellationTokenRequested() => HttpContext.RequestAborted.IsCancellationRequested;
    }
}
