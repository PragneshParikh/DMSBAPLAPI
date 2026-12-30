using DMS_BAPL_Data.DBModels;
using DMS_BAPL_Utils.Helpers;
using DMS_BAPL_Data.Repositories.WarrantyInvoiceRepo;
using DMS_BAPL_Utils.ViewModels;
using Microsoft.EntityFrameworkCore;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Configuration;
using System.Net.Http;
using System.Linq;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using System;
using System.Collections.Generic;
using System.Threading.Tasks;

namespace DMS_BAPL_Api.Controllers
{
    [ApiController]
    [Route("api/[controller]")]
    public class WarrantyInvoiceController : ControllerBase
    {
        private readonly IWarrantyInvoiceRepo _warrantyInvoiceRepo;
        private readonly ILogger<WarrantyInvoiceController> _logger;
        private readonly BapldmsvadContext _context;
        private readonly IConfiguration _configuration;

        public WarrantyInvoiceController(IWarrantyInvoiceRepo warrantyInvoiceRepo,
            ILogger<WarrantyInvoiceController> logger, BapldmsvadContext context, IConfiguration configuration)
        {
            _warrantyInvoiceRepo = warrantyInvoiceRepo;
            _logger = logger;
            _context = context;
            _configuration = configuration;
        }

        private string CurrentUserId => User?.Identity?.Name ?? "system";

        private async Task<string?> ResolveDealerCodeAsync(WarrantyInvoiceViewModel model)
        {
            if (!string.IsNullOrWhiteSpace(model.DealerCode) && !model.DealerCode.Contains("@"))
                return model.DealerCode;

            var dealerCodes = await _context.WarrantyOrders
                .Where(o => model.WarrantyOrderIds.Contains(o.Id))
                .Select(o => o.DealerCode)
                .Distinct()
                .ToListAsync();

            return dealerCodes.Count == 1 ? dealerCodes[0] : null;
        }

        [HttpPost("InsertWarrantyInvoice")]
        [ProducesResponseType(typeof(object), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> InsertWarrantyInvoice([FromBody] WarrantyInvoiceViewModel model)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            if (model.WarrantyOrderIds == null || model.WarrantyOrderIds.Count == 0)
                return BadRequest("At least one Warranty Order must be linked to this invoice.");

            var resolvedDealerCode = await ResolveDealerCodeAsync(model);
            if (string.IsNullOrWhiteSpace(resolvedDealerCode))
                return BadRequest("Selected orders must belong to exactly one dealer.");
            model.DealerCode = resolvedDealerCode;

            try
            {
                var invoiceId = await _warrantyInvoiceRepo.InsertWarrantyInvoice(model, CurrentUserId);

                return Ok(new
                {
                    message = "Warranty Invoice saved successfully.",
                    invoiceId
                });
            }
            catch (Exception ex)
            {
                var root = ex;
                while (root.InnerException != null)
                    root = root.InnerException;

                _logger.LogError(ex, "Error in InsertWarrantyInvoice. Root cause: {RootMessage}", root.Message);
                return StatusCode(500, $"An error occurred while saving the Warranty Invoice: {root.Message}");
            }
        }

        [HttpPut("UpdateWarrantyInvoice")]
        [ProducesResponseType(typeof(object), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> UpdateWarrantyInvoice([FromBody] WarrantyInvoiceViewModel model)
        {
            if (!ModelState.IsValid)
                return BadRequest(ModelState);

            if (model.WarrantyOrderIds == null || model.WarrantyOrderIds.Count == 0)
                return BadRequest("At least one Warranty Order must be linked to this invoice.");

            var resolvedDealerCode = await ResolveDealerCodeAsync(model);
            if (string.IsNullOrWhiteSpace(resolvedDealerCode))
                return BadRequest("Selected orders must belong to exactly one dealer.");
            model.DealerCode = resolvedDealerCode;

            try
            {
                var success = await _warrantyInvoiceRepo.UpdateWarrantyInvoice(model, CurrentUserId);
                if (!success)
                    return NotFound($"Warranty Invoice with Id {model.Id} not found or is not active.");

                return Ok(new
                {
                    message = "Warranty Invoice updated successfully."
                });
            }
            catch (Exception ex)
            {
                var root = ex;
                while (root.InnerException != null)
                    root = root.InnerException;

                _logger.LogError(ex, "Error in UpdateWarrantyInvoice. Root cause: {RootMessage}", root.Message);
                return StatusCode(500, $"An error occurred while updating the Warranty Invoice: {root.Message}");
            }
        }

        [HttpDelete("DeleteWarrantyInvoice/{id}")]
        [ProducesResponseType(typeof(object), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> DeleteWarrantyInvoice(int id)
        {
            try
            {
                var success = await _warrantyInvoiceRepo.DeleteWarrantyInvoice(id, CurrentUserId);
                if (!success)
                    return NotFound($"Warranty Invoice with Id {id} not found or already deleted.");

                return Ok(new { message = "Warranty Invoice deleted successfully." });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in DeleteWarrantyInvoice");
                return StatusCode(500, $"An error occurred while deleting the Warranty Invoice: {ex.Message}");
            }
        }

        [HttpGet("GetWarrantyInvoiceById/{id}")]
        [ProducesResponseType(typeof(WarrantyInvoiceViewModel), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> GetWarrantyInvoiceById(int id)
        {
            try
            {
                var result = await _warrantyInvoiceRepo.GetWarrantyInvoiceById(id);
                if (result == null)
                    return NotFound($"Warranty Invoice with Id {id} not found.");

                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in GetWarrantyInvoiceById");
                return StatusCode(500, $"An error occurred while fetching the Warranty Invoice: {ex.Message}");
            }
        }

        [HttpPost("SearchWarrantyInvoices")]
        [ProducesResponseType(typeof(WarrantyInvoiceSearchResultViewModel), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> SearchWarrantyInvoices([FromBody] WarrantyInvoiceSearchViewModel filter)
        {
            try
            {
                var result = await _warrantyInvoiceRepo.SearchWarrantyInvoices(filter);
                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in SearchWarrantyInvoices");
                return StatusCode(500, $"An error occurred while searching Warranty Invoices: {ex.Message}");
            }
        }

        [HttpGet("GetNextInvoiceNumbers")]
        [ProducesResponseType(typeof(object), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> GetNextInvoiceNumbers([FromQuery] string dealerCode)
        {
            try
            {
                var (batchNo, invoicePrefix, invoiceNo) = await _warrantyInvoiceRepo.GetNextInvoiceNumbers(dealerCode);
                return Ok(new { batchNo, invoicePrefix, invoiceNo });
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in GetNextInvoiceNumbers");
                return StatusCode(500, $"An error occurred while generating invoice numbers: {ex.Message}");
            }
        }




        [HttpGet("GetPendingOrders")]
        public async Task<IActionResult> GetPendingOrders([FromQuery] string dealerCode)
        {
            try
            {
                var result = await _warrantyInvoiceRepo.GetPendingOrders(dealerCode);
                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in GetPendingOrders");
                return StatusCode(500, $"An error occurred: {ex.Message}");
            }
        }

        [HttpGet("SearchInvoiceBatchNos")]
        [ProducesResponseType(typeof(List<string>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> SearchInvoiceBatchNos([FromQuery] string dealerCode, [FromQuery] string searchText)
        {
            try
            {
                var result = await _warrantyInvoiceRepo.SearchInvoiceBatchNos(dealerCode, searchText);
                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in SearchInvoiceBatchNos");
                return StatusCode(500, $"An error occurred while searching batch numbers: {ex.Message}");
            }
        }

        [HttpGet("SearchInvoiceNos")]
        [ProducesResponseType(typeof(List<string>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> SearchInvoiceNos([FromQuery] string dealerCode, [FromQuery] string searchText)
        {
            try
            {
                var result = await _warrantyInvoiceRepo.SearchInvoiceNos(dealerCode, searchText);
                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in SearchInvoiceNos");
                return StatusCode(500, $"An error occurred while searching invoice numbers: {ex.Message}");
            }
        }

        [HttpGet("GetDistinctInvoiceLocations")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> GetDistinctInvoiceLocations([FromQuery] string dealerCode)
        {
            try
            {
                var result = await _warrantyInvoiceRepo.GetDistinctInvoiceLocations(dealerCode);
                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in GetDistinctInvoiceLocations");
                return StatusCode(500, $"An error occurred while loading invoice locations: {ex.Message}");
            }
        }

        [HttpGet("SearchClaimInvoiceNos")]
        [ProducesResponseType(typeof(List<string>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> SearchClaimInvoiceNos([FromQuery] string dealerCode, [FromQuery] string searchText)
        {
            try
            {
                var result = await _warrantyInvoiceRepo.SearchClaimInvoiceNos(dealerCode, searchText);
                return Ok(result);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in SearchClaimInvoiceNos");
                return StatusCode(500, $"An error occurred while searching claim invoice numbers: {ex.Message}");
            }
        }

        [HttpGet("GenerateWarrantyInvoicePartPdf/{id}")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> GenerateWarrantyInvoicePartPdf(int id)
        {
            try
            {
                var pdfBytes = await _warrantyInvoiceRepo.GenerateWarrantyInvoicePartPdf(id);
                return File(pdfBytes, "application/pdf", $"WarrantyInvoicePart_{id}.pdf");
            }
            catch (InvalidOperationException ex)
            {
                return NotFound(ex.Message);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in GenerateWarrantyInvoicePartPdf");
                return StatusCode(500, $"An error occurred while generating the Part Invoice PDF: {ex.Message}");
            }
        }

        [HttpGet("GenerateWarrantyInvoiceLabourPdf/{id}")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> GenerateWarrantyInvoiceLabourPdf(int id)
        {
            try
            {
                var pdfBytes = await _warrantyInvoiceRepo.GenerateWarrantyInvoiceLabourPdf(id);
                return File(pdfBytes, "application/pdf", $"WarrantyInvoiceLabour_{id}.pdf");
            }
            catch (InvalidOperationException ex)
            {
                return NotFound(ex.Message);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in GenerateWarrantyInvoiceLabourPdf");
                return StatusCode(500, $"An error occurred while generating the Labour Invoice PDF: {ex.Message}");
            }
        }

        [HttpGet("GenerateWarrantyClaimTagPdf/{id}")]
        [ProducesResponseType(StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> GenerateWarrantyClaimTagPdf(int id)
        {
            try
            {
                var pdfBytes = await _warrantyInvoiceRepo.GenerateWarrantyClaimTagPdf(id);
                return File(pdfBytes, "application/pdf", $"WarrantyClaimTag_{id}.pdf");
            }
            catch (InvalidOperationException ex)
            {
                return NotFound(ex.Message);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Error in GenerateWarrantyClaimTagPdf");
                return StatusCode(500, $"An error occurred while generating the Warranty Claim Tag PDF: {ex.Message}");
            }
        }
    

        // ===================================================================
        // ERP submission - one raw ErpWarrantyClaimLineViewModel object per
        // ===================================================================

        //[HttpPost("UATWarrantyData")]
        //[ProducesResponseType(typeof(List<string>), StatusCodes.Status200OK)]
        //[ProducesResponseType(StatusCodes.Status400BadRequest)]
        //[ProducesResponseType(StatusCodes.Status401Unauthorized)]
        //[ProducesResponseType(StatusCodes.Status404NotFound)]
        //[ProducesResponseType(StatusCodes.Status500InternalServerError)]
        //public async Task<IActionResult> SendToERP([FromBody] SendWarrantyInvoiceToErpRequest request)
        //{
        //    string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);
        //    if (string.IsNullOrEmpty(userId))
        //        return Unauthorized("User not authorized");

        //    if (request == null || request.InvoiceId <= 0)
        //        return BadRequest("A valid invoiceId is required.");

        //    try
        //    {
        //        var (lines, header) = await BuildErpPayload(request.InvoiceId);
        //        if (lines.Count == 0)
        //            return BadRequest($"Warranty Invoice {request.InvoiceId} has no claim lines to send to ERP.");

        //        var responses = new List<string>();

        //        string? lastPoNo = null;
        //        DateTime? lastPoDate = null;

        //        foreach (var line in lines)
        //        {
        //            var (responseBody, parsed) = await PostToErpAsync(line);
        //            responses.Add(responseBody);

        //            if (parsed?.Succeed == true)
        //            {
        //                if (!string.IsNullOrWhiteSpace(parsed.PoNo))
        //                    lastPoNo = parsed.PoNo;

        //                if (!string.IsNullOrWhiteSpace(parsed.PoDate) &&
        //                    DateTime.TryParse(parsed.PoDate, out var parsedDate))
        //                    lastPoDate = parsedDate;
        //            }
        //        }


        //        if (lastPoNo != null || lastPoDate != null)
        //        {
        //            header.ErpPoNumber = lastPoNo ?? header.ErpPoNumber;
        //            header.ErpPoDate = lastPoDate ?? header.ErpPoDate;
        //            header.ErpSubmittedDate = DateTime.Now;
        //            await _context.SaveChangesAsync();
        //        }

        //        return Ok(new
        //        {
        //            invoiceLineResponses = responses
        //        });
        //    }
        //    catch (InvalidOperationException ex)
        //    {
        //        return NotFound(ex.Message);
        //    }
        //    catch (Exception ex)
        //    {
        //        _logger.LogError(ex, "Error sending Warranty Invoice {InvoiceId} to ERP", request.InvoiceId);
        //        return StatusCode(500, $"An error occurred while sending Warranty Invoice {request.InvoiceId} to ERP: {ex.Message}");
        //    }
        //}



        [HttpPost("UATWarrantyData")]
        [ProducesResponseType(typeof(List<string>), StatusCodes.Status200OK)]
        [ProducesResponseType(StatusCodes.Status400BadRequest)]
        [ProducesResponseType(StatusCodes.Status401Unauthorized)]
        [ProducesResponseType(StatusCodes.Status404NotFound)]
        [ProducesResponseType(StatusCodes.Status500InternalServerError)]
        public async Task<IActionResult> SendToERP([FromBody] SendWarrantyInvoiceToErpRequest request)
        {
            string userId = GetUserInfoFromToken.GetUserIdFromToken(HttpContext);

            if (string.IsNullOrEmpty(userId))
                return Unauthorized("User not authorized");

            if (request == null || request.InvoiceId <= 0)
                return BadRequest("A valid invoiceId is required.");

            try
            {
                // STEP 1: Build ERP Payload
                var (lines, header) = await BuildErpPayload(request.InvoiceId);

                if (lines.Count == 0)
                    return BadRequest(
                        $"Warranty Invoice {request.InvoiceId} has no claim lines to send to ERP.");

                var responses = new List<string>();

                string? lastPoNo = null;
                DateTime? lastPoDate = null;

                bool anySucceeded = false;
                var uniqueIds = new List<string>();

                // STEP 2: Send Data to ERP
                foreach (var line in lines)
                {
                    var (responseBody, parsed) = await PostToErpAsync(line);

                    responses.Add(responseBody);

                    _logger.LogInformation(
                        "ERP Response for InvoiceId {InvoiceId}: {Response}",
                        request.InvoiceId,
                        responseBody);

                    if (parsed?.Succeed == true)
                    {
                        anySucceeded = true;

                        var sentUniqueId = !string.IsNullOrWhiteSpace(parsed.UniqueId)
                            ? parsed.UniqueId
                            : line.UniqueId.ToString();
                        uniqueIds.Add(sentUniqueId);

                        if (!string.IsNullOrWhiteSpace(parsed.PoNo))
                            lastPoNo = parsed.PoNo;

                        if (!string.IsNullOrWhiteSpace(parsed.PoDate) &&
                            DateTime.TryParse(parsed.PoDate, out var parsedDate))
                        {
                            lastPoDate = parsedDate;
                        }
                    }
                }

                // STEP 3: Get Linked Warranty Order IDs
                var orderIds = await _context.WarrantyInvoiceDetails
                    .Where(d => d.WarrantyInvoiceHeaderId == request.InvoiceId)
                    .Select(d => d.WarrantyOrderHeaderId)
                    .Distinct()
                    .ToListAsync();

                // STEP 4: Get PO Details from WarrantyOrders
                var orderPo = await _context.WarrantyOrders
                    .Where(o =>
                        orderIds.Contains(o.Id) &&
                        o.ErpPoNumber != null &&
                        o.ErpPoNumber != "")
                    .OrderByDescending(o => o.ErpPoDate)
                    .Select(o => new
                    {
                        o.ErpPoNumber,
                        o.ErpPoDate
                    })
                    .FirstOrDefaultAsync();

                // STEP 5: Update Warranty Invoice Header
                // ERP Response gets first priority.
                // If ERP response does not contain PO details,
                // use existing PO details from WarrantyOrders.

                header.ErpPoNumber =
                    lastPoNo ??
                    orderPo?.ErpPoNumber ??
                    header.ErpPoNumber;

                header.ErpPoDate =
                    lastPoDate ??
                    orderPo?.ErpPoDate ??
                    header.ErpPoDate;

                if (anySucceeded)
                {
                    header.ErpSubmittedDate = DateTime.Now;
                    header.ErpUniqueId = string.Join(",", uniqueIds.Distinct());
                }

                // STEP 6: Save WarrantyInvoices Table
                await _context.SaveChangesAsync();

                _logger.LogInformation(
                    "Warranty Invoice Updated. InvoiceId: {InvoiceId}, ERP PO: {PoNo}, PO Date: {PoDate}",
                    request.InvoiceId,
                    header.ErpPoNumber,
                    header.ErpPoDate);

                return Ok(new
                {
                    message = "Warranty Invoice ERP submission completed.",
                    invoiceId = request.InvoiceId,
                    erpPoNumber = header.ErpPoNumber,
                    erpPoDate = header.ErpPoDate,
                    invoiceLineResponses = responses
                });
            }
            catch (InvalidOperationException ex)
            {
                _logger.LogError(ex,
                    "Warranty Invoice validation error: {InvoiceId}",
                    request.InvoiceId);

                return NotFound(ex.Message);
            }
            catch (Exception ex)
            {
                _logger.LogError(ex,
                    "Error sending Warranty Invoice {InvoiceId} to ERP",
                    request.InvoiceId);

                return StatusCode(
                    500,
                    $"An error occurred while sending Warranty Invoice {request.InvoiceId} to ERP: {ex.Message}");
            }
        }




        //private async Task<(List<ErpWarrantyClaimLineViewModel> Lines, WarrantyInvoice Header)> BuildErpPayload(int invoiceId)
        //{
        //    var header = await _context.WarrantyInvoices.FirstOrDefaultAsync(x => x.Id == invoiceId)
        //        ?? throw new InvalidOperationException($"Warranty Invoice with Id {invoiceId} not found.");

        //    var dealer = !string.IsNullOrWhiteSpace(header.DealerCode)
        //        ? await _context.DealerMasters.FirstOrDefaultAsync(d => d.Dealercode == header.DealerCode)
        //        : null;
        //    //string vendorPoNo = header.ErpPoNumber ?? "";
        //    //string vendorPoDate = header.ErpPoDate?.ToString("dd-MM-yyyy") ?? "";

        //    var orderIds = await _context.WarrantyInvoiceDetails
        //        .Where(d => d.WarrantyInvoiceHeaderId == invoiceId)
        //        .Select(d => d.WarrantyOrderHeaderId)
        //        .ToListAsync();


        //    var po = await _context.WarrantyOrders
        //      .Where(o => orderIds.Contains(o.Id) && o.ErpPoNumber != null)
        //      .Select(o => new { o.ErpPoNumber, o.ErpPoDate })
        //      .FirstOrDefaultAsync();

        //    string vendorPoNo = po?.ErpPoNumber ?? header.ErpPoNumber ?? "";
        //    string vendorPoDate = (po?.ErpPoDate ?? header.ErpPoDate)?.ToString("dd-MM-yyyy") ?? "";



        //    // Only "Part" lines - Labour is excluded from what's sent to the ERP.
        //    var gridRows = await _context.WarrantyOrderGridDetails
        //        .Where(g => orderIds.Contains(g.WarrantyOrderHeaderId) && g.ItemType == "Part")
        //        .ToListAsync();

        //    var lines = new List<ErpWarrantyClaimLineViewModel>();
        //    int srNo = 1;

        //    foreach (var g in gridRows)
        //    {
        //        var chassisDetail = !string.IsNullOrWhiteSpace(g.ChassisNo)
        //            ? await _context.ChassisDetails.FirstOrDefaultAsync(c => c.ChassisNo == g.ChassisNo)
        //            : null;

        //        string? modelName = null;
        //        if (!string.IsNullOrWhiteSpace(chassisDetail?.ItemCode))
        //        {
        //            var item = await _context.ItemMasters.FirstOrDefaultAsync(i => i.Itemcode == chassisDetail.ItemCode);
        //            modelName = item?.Itemname ?? item?.Displayname;
        //        }

        //        var claimFfirId = await _context.WarrantyJcclaims
        //            .Where(c => c.Id == g.WarrantyJcclaimId)
        //            .Select(c => c.Ffirid)
        //            .FirstOrDefaultAsync();

        //        DateTime? failureDate = claimFfirId.HasValue
        //            ? await _context.Ffirheaders.Where(f => f.Id == claimFfirId.Value).Select(f => f.FailureDate).FirstOrDefaultAsync()
        //            : null;

        //        var claimDetail = await _context.WarrantyJcclaimDetails
        //            .Where(d => d.WarrantyJcclaimHeaderId == g.WarrantyJcclaimId && d.ItemType == g.ItemType)
        //            .FirstOrDefaultAsync();

        //        decimal totalTax = (g.CgstAmount ?? 0) + (g.SgstAmount ?? 0) + (g.IgstAmount ?? 0);
        //        decimal qty = g.Quantity ?? 0;
        //        decimal rate = qty > 0 ? Math.Round(((g.TotalAmount ?? 0) - totalTax) / qty, 2) : 0;

        //        lines.Add(new ErpWarrantyClaimLineViewModel
        //        {
        //            SlNo = srNo++,
        //            DealerName = dealer?.Compname ?? "",
        //            DealerCode = header.DealerCode ?? "",
        //            Location = g.LocationName ?? "",
        //            LocationCity = "",
        //            JobNo = Truncate(g.JobCardNo, 20),
        //            JobDate = g.JobCardDate?.ToString("dd-MM-yyyy") ?? "",
        //            ClaimNo = g.ClaimNo ?? "",
        //            ClaimDate = g.ClaimDate?.ToString("dd-MM-yyyy") ?? "",
        //            Kms = ((int?)g.Kms)?.ToString() ?? "",
        //            VehicleSaleDate = chassisDetail?.SaleDate?.ToString("dd-MM-yyyy") ?? "",
        //            PartFailureDate = failureDate?.ToString("dd-MM-yyyy") ?? "",
        //            ServiceType = g.ServiceHead ?? "",
        //            ChassisNo = g.ChassisNo ?? "",
        //            ModelName = modelName ?? "",
        //            Variants = "",
        //            PartCode = g.PartCode ?? "",
        //            PartName = g.PartName ?? "",
        //            Qty = qty,
        //            Rate = rate,
        //            CgstPercent = (g.CgstPercent ?? 0).ToString("0.##"),
        //            CgstAmount = g.CgstAmount ?? 0,
        //            SgstPercent = (g.SgstPercent ?? 0).ToString("0.##"),
        //            SgstAmount = g.SgstAmount ?? 0,
        //            IgstPercent = (g.IgstPercent ?? 0).ToString("0.##"),
        //            IgstAmount = g.IgstAmount ?? 0,
        //            Amount = g.TotalAmount ?? 0,
        //            DealerObservation = claimDetail?.DealerObservation ?? "",
        //            Rca = claimDetail?.RootCauseAnalysis ?? "",
        //            InvoiceRefNo = "",
        //            InvoiceNo = g.InvoiceNo ?? "",
        //            InvoiceDate = g.InvoiceDate?.ToString("dd-MM-yyyy") ?? "",
        //            DocNo = $"{header.InvoicePrefix}{header.InvoiceNo}",
        //            DocDate = header.InvoiceDate?.ToString("dd-MM-yyyy") ?? "",
        //            VendorPoNo = vendorPoNo,
        //            VendorPoDate = vendorPoDate,
        //            PoNo = "",
        //            PoDate = "",
        //            Total = g.TotalAmount ?? 0,
        //            UniqueId = await GetNextErpUniqueIdAsync(),
        //        });
        //    }

        //    return (lines, header);
        //}



        private async Task<(List<ErpWarrantyClaimLineViewModel> Lines, WarrantyInvoice Header)> BuildErpPayload(int invoiceId)
        {
            _logger.LogInformation(
                "Starting BuildErpPayload for InvoiceId: {InvoiceId}",
                invoiceId
            );

            // STEP 1: Get Invoice Header
            var header = await _context.WarrantyInvoices
                .FirstOrDefaultAsync(x => x.Id == invoiceId)
                ?? throw new InvalidOperationException(
                    $"Warranty Invoice with Id {invoiceId} not found."
                );

            _logger.LogInformation(
                "Invoice Header Found. InvoiceNo: {InvoiceNo}, DealerCode: {DealerCode}",
                header.InvoiceNo,
                header.DealerCode
            );

            // STEP 2: Get Dealer Details
            var dealer = !string.IsNullOrWhiteSpace(header.DealerCode)
                ? await _context.DealerMasters
                    .FirstOrDefaultAsync(d => d.Dealercode == header.DealerCode)
                : null;

            // STEP 3: Get Warranty Order IDs linked to Invoice
            var orderIds = await _context.WarrantyInvoiceDetails
                .Where(d => d.WarrantyInvoiceHeaderId == invoiceId)
                .Select(d => d.WarrantyOrderHeaderId)
                .Distinct()
                .ToListAsync();

            _logger.LogInformation(
                "InvoiceId: {InvoiceId}, Linked OrderIds: {OrderIds}",
                invoiceId,
                string.Join(",", orderIds)
            );

            if (orderIds.Count == 0)
            {
                throw new InvalidOperationException(
                    $"No Warranty Orders linked to Invoice {invoiceId}."
                );
            }

            // STEP 4: Get Vendor PO Details
            //var po = await _context.WarrantyOrders
            //    .Where(o =>
            //        orderIds.Contains(o.Id) &&
            //        o.ErpPoNumber != null &&
            //        o.ErpPoNumber != "")
            //    .Select(o => new
            //    {
            //        o.ErpPoNumber,
            //        o.ErpPoDate
            //    })
            //    .FirstOrDefaultAsync();

            //string vendorPoNo =
            //    po?.ErpPoNumber ?? header.ErpPoNumber ?? "";

            //string vendorPoDate =
            //    (po?.ErpPoDate ?? header.ErpPoDate)?
            //    .ToString("dd-MM-yyyy") ?? "";

            //_logger.LogInformation(
            //    "Vendor PO Number: {PoNo}, PO Date: {PoDate}",
            //    vendorPoNo,
            //    vendorPoDate
            //);


            // STEP 4: Get Vendor PO Details from Warranty Order

            var po = await _context.WarrantyOrders
                .Where(o =>
                    orderIds.Contains(o.Id) &&
                    !string.IsNullOrWhiteSpace(o.ErpPoNumber))
                .OrderByDescending(o => o.ErpSubmittedDate)
                .Select(o => new
                {
                    o.ErpPoNumber,
                    o.ErpPoDate,
                    o.ErpSubmittedDate,
                    o.ErpUniqueId
                })
                .FirstOrDefaultAsync();

            _logger.LogInformation(
                "PO Details Found: PO Number: {PoNo}, PO Date: {PoDate}",
                po?.ErpPoNumber,
                po?.ErpPoDate
            );

            // Get PO details
            string vendorPoNo =
                po?.ErpPoNumber ?? header.ErpPoNumber ?? "";

            DateTime? vendorPoDate =
                po?.ErpPoDate ?? header.ErpPoDate;

            // IMPORTANT:
            // Copy Warranty Order PO details into Warranty Invoice Header
            if (po != null)
            {
                header.ErpPoNumber = po.ErpPoNumber;
                header.ErpPoDate = po.ErpPoDate;

                _logger.LogInformation(
                    "Updating Warranty Invoice Header. InvoiceId: {InvoiceId}, PO Number: {PoNo}, PO Date: {PoDate}",
                    invoiceId,
                    header.ErpPoNumber,
                    header.ErpPoDate
                );

                await _context.SaveChangesAsync();
            }
            else
            {
                _logger.LogWarning(
                    "No ERP PO Number found for linked Warranty Orders. InvoiceId: {InvoiceId}",
                    invoiceId
                );
            }

            _logger.LogInformation(
                "Final Vendor PO Number: {PoNo}, PO Date: {PoDate}",
                vendorPoNo,
                vendorPoDate
                    ?.ToString("dd-MM-yyyy") ?? ""
            );


            // STEP 5: Get ALL Warranty Order Grid Rows
            // First get all rows. Then identify Part rows.
            // This helps identify ItemType mismatch.

            var allGridRows = await _context.WarrantyOrderGridDetails
                .Where(g => orderIds.Contains(g.WarrantyOrderHeaderId))
                .ToListAsync();

            _logger.LogInformation(
                "Total Warranty Order Grid Rows: {Count}",
                allGridRows.Count
            );

            if (allGridRows.Count == 0)
            {
                throw new InvalidOperationException(
                    $"No Grid Details found for OrderIds: {string.Join(",", orderIds)}"
                );
            }

            // STEP 6: Log Actual ItemType Values
            foreach (var row in allGridRows)
            {
                _logger.LogInformation(
                    "OrderId: {OrderId}, ItemType: {ItemType}, PartCode: {PartCode}",
                    row.WarrantyOrderHeaderId,
                    row.ItemType,
                    row.PartCode
                );
            }

            // STEP 7: Filter Part Rows Only
            var gridRows = allGridRows
                .Where(g =>
                    !string.IsNullOrWhiteSpace(g.ItemType) &&
                    g.ItemType.Trim().Equals(
                        "Part",
                        StringComparison.OrdinalIgnoreCase
                    ))
                .ToList();

            _logger.LogInformation(
                "Total Part Rows for ERP: {Count}",
                gridRows.Count
            );

            if (gridRows.Count == 0)
            {
                throw new InvalidOperationException(
                    "No Part rows found in Warranty Order Grid Details. " +
                    "Please verify ItemType values."
                );
            }

            // STEP 8: Prepare ERP Lines
            var lines = new List<ErpWarrantyClaimLineViewModel>();

            int srNo = 1;

            foreach (var g in gridRows)
            {
                _logger.LogInformation(
                    "Processing ERP Line. SrNo: {SrNo}, OrderId: {OrderId}, PartCode: {PartCode}",
                    srNo,
                    g.WarrantyOrderHeaderId,
                    g.PartCode
                );

                // Get Chassis Details
                var chassisDetail = !string.IsNullOrWhiteSpace(g.ChassisNo)
                    ? await _context.ChassisDetails
                        .FirstOrDefaultAsync(c => c.ChassisNo == g.ChassisNo)
                    : null;

                // Get Model Name
                string? modelName = null;

                if (!string.IsNullOrWhiteSpace(chassisDetail?.ItemCode))
                {
                    var item = await _context.ItemMasters
                        .FirstOrDefaultAsync(
                            i => i.Itemcode == chassisDetail.ItemCode
                        );

                    modelName = item?.Itemname ?? item?.Displayname;
                }

                // Get FFIR ID
                var claimFfirId = await _context.WarrantyJcclaims
                    .Where(c => c.Id == g.WarrantyJcclaimId)
                    .Select(c => c.Ffirid)
                    .FirstOrDefaultAsync();

                // Get Part Failure Date
                DateTime? failureDate = claimFfirId.HasValue
                    ? await _context.Ffirheaders
                        .Where(f => f.Id == claimFfirId.Value)
                        .Select(f => f.FailureDate)
                        .FirstOrDefaultAsync()
                    : null;

                // Get Claim Details
                var claimDetail = await _context.WarrantyJcclaimDetails
                    .Where(d =>
                        d.WarrantyJcclaimHeaderId == g.WarrantyJcclaimId &&
                        d.ItemType == g.ItemType
                    )
                    .FirstOrDefaultAsync();

                // Calculate Tax and Amount
                decimal totalTax =
                    (g.CgstAmount ?? 0) +
                    (g.SgstAmount ?? 0) +
                    (g.IgstAmount ?? 0);

                decimal qty = g.Quantity ?? 0;

                decimal rate = qty > 0
                    ? Math.Round(
                        ((g.TotalAmount ?? 0) - totalTax) / qty,
                        2
                    )
                    : 0;

                // STEP 9: Create ERP Payload Line
                var line = new ErpWarrantyClaimLineViewModel
                {
                    SlNo = srNo++,

                    DealerName = dealer?.Compname ?? "",
                    DealerCode = header.DealerCode ?? "",

                    Location = g.LocationName ?? "",
                    LocationCity = "",

                    JobNo = Truncate(g.JobCardNo, 20),
                    JobDate = g.JobCardDate?.ToString("dd-MM-yyyy") ?? "",

                    ClaimNo = g.ClaimNo ?? "",
                    ClaimDate = g.ClaimDate?.ToString("dd-MM-yyyy") ?? "",

                    Kms = ((int?)g.Kms)?.ToString() ?? "",

                    VehicleSaleDate =
                        chassisDetail?.SaleDate?.ToString("dd-MM-yyyy") ?? "",

                    PartFailureDate =
                        failureDate?.ToString("dd-MM-yyyy") ?? "",

                    ServiceType = g.ServiceHead ?? "",

                    ChassisNo = g.ChassisNo ?? "",
                    ModelName = modelName ?? "",
                    Variants = "",

                    PartCode = g.PartCode ?? "",
                    PartName = g.PartName ?? "",

                    Qty = qty,
                    Rate = rate,

                    CgstPercent = (g.CgstPercent ?? 0).ToString("0.##"),
                    CgstAmount = g.CgstAmount ?? 0,

                    SgstPercent = (g.SgstPercent ?? 0).ToString("0.##"),
                    SgstAmount = g.SgstAmount ?? 0,

                    IgstPercent = (g.IgstPercent ?? 0).ToString("0.##"),
                    IgstAmount = g.IgstAmount ?? 0,

                    Amount = g.TotalAmount ?? 0,

                    DealerObservation =
                        claimDetail?.DealerObservation ?? "",

                    Rca = claimDetail?.RootCauseAnalysis ?? "",

                    InvoiceRefNo = "",
                    InvoiceNo = g.InvoiceNo ?? "",
                    InvoiceDate = g.InvoiceDate?.ToString("dd-MM-yyyy") ?? "",

                    DocNo = $"{header.InvoicePrefix}{header.InvoiceNo}",

                    DocDate =
                        header.InvoiceDate?.ToString("dd-MM-yyyy") ?? "",

                    VendorPoNo = vendorPoNo,
                    // VendorPoDate = vendorPoDate,
                    VendorPoDate = vendorPoDate?.ToString("dd-MM-yyyy") ?? "",

                    PoNo = "",
                    PoDate = "",

                    Total = g.TotalAmount ?? 0,

                    UniqueId = await GetNextErpUniqueIdAsync()
                };

                lines.Add(line);

                _logger.LogInformation(
                    "ERP Line Created. SrNo: {SrNo}, PartCode: {PartCode}, UniqueId: {UniqueId}",
                    line.SlNo,
                    line.PartCode,
                    line.UniqueId
                );
            }

            // STEP 10: Final ERP Payload Validation
            _logger.LogInformation(
                "ERP Payload Completed. InvoiceId: {InvoiceId}, Total Lines: {Count}",
                invoiceId,
                lines.Count
            );

            return (lines, header);
        }


        private static string Truncate(string? value, int maxLen) =>
            string.IsNullOrEmpty(value) || value.Length <= maxLen ? value ?? "" : value[..maxLen];
        private async Task<int> GetNextErpUniqueIdAsync()
        {
            var connection = _context.Database.GetDbConnection();
            var shouldClose = connection.State != System.Data.ConnectionState.Open;
            if (shouldClose)
                await connection.OpenAsync();

            try
            {
                using var cmd = connection.CreateCommand();
                cmd.CommandText = "SELECT NEXT VALUE FOR dbo.ErpUniqueIdSequence";
                var result = await cmd.ExecuteScalarAsync();
                return Convert.ToInt32(result);
            }
            finally
            {
                if (shouldClose)
                    await connection.CloseAsync();
            }
        }

 
        private class ErpLineResponse
        {
            public bool Succeed { get; set; }
            public string? UniqueId { get; set; }
            public string? ConfirmMessage { get; set; }

            [JsonPropertyName("PO No")]
            public string? PoNo { get; set; }

            [JsonPropertyName("PO Date")]
            public string? PoDate { get; set; }
        }

 
        private async Task<(string ResponseBody, ErpLineResponse? Parsed)> PostToErpAsync(ErpWarrantyClaimLineViewModel line)
        {
            var baseUrl = _configuration["ErpIntegration:BaseUrl"]
               // ?? "https://uatbaplai-cpapc4h7gvdkfxh4.centralindia-01.azurewebsites.net";
               ?? "https://baplliveai.azurewebsites.net";

            var path = _configuration["ErpIntegration:WarrantyDataPath"] ?? "/api/UATWarrantyData";
            var requestUrl = $"{baseUrl.TrimEnd('/')}{path}";

            const int maxAttempts = 5;

            for (int attempt = 1; attempt <= maxAttempts; attempt++)
            {
                using var client = new HttpClient();
                var json = JsonSerializer.Serialize(line);
                var content = new StringContent(json, Encoding.UTF8, "application/json");
                var response = await client.PostAsync(requestUrl, content);
                var responseBody = await response.Content.ReadAsStringAsync();

                await LogApiTrackingAsync("WarrantyInvoice/UATWarrantyData", json, $"{(int)response.StatusCode} (attempt {attempt})", responseBody);

                response.EnsureSuccessStatusCode();

                ErpLineResponse? parsed;
                try
                {
                    parsed = JsonSerializer.Deserialize<ErpLineResponse>(responseBody);
                }
                catch (JsonException)
                {
                    // FIXED: return type now carries the parsed object too (was
                    // just the raw string), so SendToERP can read Succeed/PoNo/PoDate.
                    return (responseBody, null);
                }

                bool isDuplicateId = parsed != null && !parsed.Succeed &&
                    (parsed.ConfirmMessage?.Contains("already exist", StringComparison.OrdinalIgnoreCase) ?? false);

                if (!isDuplicateId || attempt == maxAttempts)
                    return (responseBody, parsed);

                line.UniqueId = await GetNextErpUniqueIdAsync();
            }

            throw new InvalidOperationException("Failed to submit line to ERP after retrying with new UniqueIds.");
        }
        private async Task LogApiTrackingAsync(string endpoint, string? payload, string? status, string? response)
        {
            try
            {
                await _context.Database.ExecuteSqlInterpolatedAsync($@"
            INSERT INTO APITracking (endpoint, dateofhit, payload, status, response)
            VALUES ({endpoint}, {DateTime.Now}, {payload}, {status}, {response})");
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Failed to write APITracking row");
            }
        }
    }
}