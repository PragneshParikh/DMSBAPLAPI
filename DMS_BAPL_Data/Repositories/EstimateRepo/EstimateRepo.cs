using DMS_BAPL_Data.DBModels;
using DMS_BAPL_Utils.ViewModels;
using Microsoft.EntityFrameworkCore;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace DMS_BAPL_Data.Repositories.EstimateRepo
{
    public class EstimateRepo : IEstimateRepo
    {
        private readonly BapldmsvadContext _context;

        public EstimateRepo(BapldmsvadContext context)
        {
            _context = context;
        }

        // Materializes JobType.Id -> JobTypeName once, then used as an
        // in-memory lookup — same pattern as GetFinancierNameLookupAsync /
        // GetLocationLookupAsync elsewhere in this codebase, to avoid
        // relying on EF Core translating a conditional join correctly.
        private async Task<Dictionary<int, string>> GetJobTypeNameLookupAsync()
        {
            var types = await _context.JobTypes.AsNoTracking().ToListAsync();
            return types
                .Where(t => t.JobTypeName != null)
                .GroupBy(t => t.Id)
                .ToDictionary(g => g.Key, g => g.First().JobTypeName!);
        }

        // Resolves a LedgerMasters.Id -> LedgerName, used to print the
        // Insurance Party's display name on the PDF (Angular resolves this
        // client-side for the edit form, but the PDF is built server-side
        // with no Angular around to do that lookup).
        private async Task<string?> GetLedgerNameAsync(int? ledgerId)
        {
            if (!ledgerId.HasValue) return null;

            return await _context.LedgerMasters
                .AsNoTracking()
                .Where(x => x.Id == ledgerId.Value)
                .Select(x => x.LedgerName)
                .FirstOrDefaultAsync();
        }
        private async Task<Dictionary<int, (int? JobNo, DateTime? CreatedDate)>> GetJobCardNoLookupAsync(List<int> estimateIds)
        {
            if (estimateIds.Count == 0) return new Dictionary<int, (int?, DateTime?)>();

            var rows = await _context.JobCardHeaders
                .AsNoTracking()
                .Where(x => x.Jobestmate.HasValue && estimateIds.Contains(x.Jobestmate.Value))
                .Select(x => new { EstimateId = x.Jobestmate!.Value, x.JobNo, x.CreatedDate })
                .ToListAsync();

            return rows
                .GroupBy(x => x.EstimateId)
                .ToDictionary(g => g.Key, g =>
                {
                    var latest = g.OrderByDescending(x => x.JobNo).First();
                    return (latest.JobNo, (DateTime?)latest.CreatedDate);
                });
        }

        public async Task<int> CreateAsync(EstimateHeader header)
        {
            using var transaction = await _context.Database.BeginTransactionAsync();
            try
            {
                var details = header.EstimateDetails;
                header.EstimateDetails = new List<EstimateDetail>();

                _context.EstimateHeaders.Add(header);
                await _context.SaveChangesAsync();

                foreach (var d in details)
                {
                    d.EstimateHeaderId = header.Id;
                    _context.EstimateDetails.Add(d);
                }
                await _context.SaveChangesAsync();

                await transaction.CommitAsync();
                return header.Id;
            }
            catch
            {
                await transaction.RollbackAsync();
                throw;
            }
        }

        public async Task<EstimateHeader?> GetByIdAsync(int id)
        {
            try
            {
                return await _context.EstimateHeaders
                    .Include(x => x.EstimateDetails)
                    .FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted);
            }
            catch
            {
                throw;
            }
        }

        public async Task<string?> GetJobTypeNameAsync(int? jobTypeId)
        {
            if (!jobTypeId.HasValue) return null;

            try
            {
                return await _context.JobTypes
                    .AsNoTracking()
                    .Where(x => x.Id == jobTypeId.Value)
                    .Select(x => x.JobTypeName)
                    .FirstOrDefaultAsync();
            }
            catch
            {
                throw;
            }
        }

        public async Task<EstimatePagedResponse> GetAllAsync(EstimateFilterModel filter)
        {
            try
            {
                var query = _context.EstimateHeaders
                    .AsNoTracking()
                    .Where(x => !x.IsDeleted);

                if (!string.IsNullOrWhiteSpace(filter.DealerCode))
                    query = query.Where(x => x.DealerCode == filter.DealerCode);

                if (!string.IsNullOrWhiteSpace(filter.ChassisNo))
                    query = query.Where(x => x.ChassisNo != null && x.ChassisNo.Contains(filter.ChassisNo));

                if (!string.IsNullOrWhiteSpace(filter.EstimationNo))
                    query = query.Where(x => x.EstimationNo != null && x.EstimationNo.Contains(filter.EstimationNo));

                if (filter.FromDate.HasValue)
                    query = query.Where(x => x.EstimateDate.Date >= filter.FromDate.Value.Date);

                if (filter.ToDate.HasValue)
                    query = query.Where(x => x.EstimateDate.Date <= filter.ToDate.Value.Date);

                var totalRecords = await query.CountAsync();

                var rawRows = await query
                    .OrderBy(x => x.EstimateDate)
                    .ThenBy(x => x.Id)
                    .Skip((filter.PageIndex - 1) * filter.PageSize)
                    .Take(filter.PageSize)
                    .ToListAsync();

                var jobTypeLookup = await GetJobTypeNameLookupAsync();
                var jobCardLookup = await GetJobCardNoLookupAsync(rawRows.Select(x => x.Id).ToList());

                var data = rawRows.Select(x =>
                {
                    jobCardLookup.TryGetValue(x.Id, out var jobCard); // (null, null) if no job card yet

                    return new EstimateResponseViewModel
                    {
                        Id = x.Id,
                        EstimationNo = x.EstimationNo,
                        EstimateDate = x.EstimateDate,
                        ChassisNo = x.ChassisNo,
                        CustomerName = x.CustomerName,
                        CustomerMobile = x.CustomerMobile,
                        CustomerAddress = x.CustomerAddress,
                        CustomerPin = x.CustomerPin,
                        CustomerEmail = x.CustomerEmail,
                        CustomerCity = x.CustomerCity,
                        CustomerState = x.CustomerState,
                        Kms = x.Kms,
                        JobTypeId = x.JobTypeId,
                        JobTypeName = x.JobTypeId.HasValue && jobTypeLookup.TryGetValue(x.JobTypeId.Value, out var jtName)
                            ? jtName : null,

                        // ── Insurance ──
                        InsuranceId = x.InsuranceId,
                        InsDescription = x.InsDescription,
                        SurveyorName = x.SurveyorName,
                        ContactNumber = x.ContactNumber,
                        PolicyNo = x.PolicyNo,
                        InsValidTill = x.InsValidTill,
                        ZeroDepo = x.ZeroDepo,

                        // Job Card created from this estimate, if any
                        JobCardNo = jobCard.JobNo,
                        JobCardCreatedDate = jobCard.CreatedDate,

                        DealerCode = x.DealerCode,
                        Status = x.Status,
                        CreatedDate = x.CreatedDate
                    };
                }).ToList();

                return new EstimatePagedResponse
                {
                    Data = data,
                    TotalRecords = totalRecords,
                    PageIndex = filter.PageIndex,
                    PageSize = filter.PageSize
                };
            }
            catch
            {
                throw;
            }
        }

        public void RemoveDetails(IEnumerable<EstimateDetail> details)
        {
            _context.EstimateDetails.RemoveRange(details);
        }

        public async Task UpdateAsync(EstimateHeader entity)
        {
            try
            {
                await _context.SaveChangesAsync();
            }
            catch
            {
                throw;
            }
        }

        public async Task<bool> DeleteAsync(int id)
        {
            try
            {
                var entity = await _context.EstimateHeaders.FindAsync(id);
                if (entity == null) return false;

                entity.IsDeleted = true;
                await _context.SaveChangesAsync();
                return true;
            }
            catch
            {
                throw;
            }
        }

        public async Task<string?> GetLastEstimationNoAsync()
        {
            try
            {
                return await _context.EstimateHeaders
                    .OrderByDescending(x => x.Id)
                    .Select(x => x.EstimationNo)
                    .FirstOrDefaultAsync();
            }
            catch
            {
                throw;
            }
        }

        public async Task<List<JobTypeDropdownItem>> GetJobTypesAsync()
        {
            try
            {
                return await _context.JobTypes
                    .AsNoTracking()
                    .Select(x => new JobTypeDropdownItem
                    {
                        Id = x.Id,
                        JobTypeName = x.JobTypeName
                    })
                    .OrderBy(x => x.JobTypeName)
                    .ToListAsync();
            }
            catch
            {
                throw;
            }
        }

        public async Task<List<PartSearchResultViewModel>> SearchPartsAsync(string query, int maxResults = 20)
        {
            try
            {
                var take = Math.Clamp(maxResults, 1, 200);
                var q = (query ?? "").Trim();
                var partsQuery = _context.PartWiseLabourMasters.AsNoTracking()
                    .Where(x => x.IsActive != false);

                if (!string.IsNullOrWhiteSpace(q))
                {
                    partsQuery = partsQuery.Where(x =>
                        (x.PartCode != null && x.PartCode.Contains(q)) ||
                        (x.PartDescription != null && x.PartDescription.Contains(q)));
                }

                return await partsQuery
                    .OrderBy(x => x.PartCode)
                    .Take(take)
                    .Select(x => new PartSearchResultViewModel
                    {
                        ItemCode = x.PartCode,
                        ItemDescription = x.PartDescription,
                        Rate = (decimal)x.LabourRate,
                        CgstPercent = (decimal)x.Cgst,
                        SgstPercent = (decimal)x.Sgst,
                        IgstPercent = (decimal)x.Igst,

                        // ── Linked Labour ──
                        // Same row already carries the associated labour's
                        // own code/name/rate/tax — expose it so the
                        // frontend can auto-add it to the Labour grid.
                        LinkedLabourCode = x.LabourCode,
                        LinkedLabourDescription = x.LabourName,
                        LinkedLabourRate = (decimal)x.LabourRate,
                        LinkedLabourCgstPercent = (decimal)x.Cgst,
                        LinkedLabourSgstPercent = (decimal)x.Sgst,
                        LinkedLabourIgstPercent = (decimal)x.Igst
                    })
                    .ToListAsync();
            }
            catch
            {
                throw;
            }
        }

        public async Task<List<LabourSearchResultViewModel>> SearchLabourAsync(string query, int maxResults = 20)
        {
            try
            {
                var take = Math.Clamp(maxResults, 1, 200);
                var q = (query ?? "").Trim();

                var labourQuery = _context.LabourMasters.AsNoTracking()
                    .Where(x => x.IsLabourActive != false);

                if (!string.IsNullOrWhiteSpace(q))
                {
                    labourQuery = labourQuery.Where(x =>
                        (x.LabourCode != null && x.LabourCode.Contains(q)) ||
                        (x.LabourDescription != null && x.LabourDescription.Contains(q)));
                }

                return await labourQuery
                    .OrderBy(x => x.LabourCode)
                    .Take(take)
                    .Select(x => new LabourSearchResultViewModel
                    {
                        LabourCode = x.LabourCode,
                        LabourDescription = x.LabourDescription,
                        Rate = (decimal)x.LabourRate,
                        CgstPercent = (decimal)x.Cgst,
                        SgstPercent = (decimal)x.Sgst,
                        IgstPercent = (decimal)x.Igst
                    })
                    .ToListAsync();
            }
            catch
            {
                throw;
            }
        }

        // ------------------------------------------------------------------------------------------------------------
        // 01.01.2027 Estimate parts / labour
        //  - Parts = Spares Item Master (/workshop/item-master, group 1 "Spares"), active, common + this dealer's items;
        //    rate = customer price (MRP). Before, parts came from the Part-wise Labour master, so the "part" rate was
        //    the LABOUR rate. The part's linked labour (Part-wise Labour master) still comes along.
        //  - Labour = Labour Rate Master: model-wise (LabourMaster) + part-wise (PartWiseLabourMaster), one row per code.
        //  - GST: dealer state = customer state (or either unknown) -> CGST + SGST only; other state -> IGST only.
        //    Before, CGST + SGST + IGST were all added (e.g. 9 + 9 + 18 = 36 %).
        // ------------------------------------------------------------------------------------------------------------
        private async Task<bool> IsInterStateAsync(string? dealerCode, string? customerState)
        {
            if (string.IsNullOrWhiteSpace(dealerCode) || string.IsNullOrWhiteSpace(customerState)) return false;
            var dealerState = await _context.DealerMasters.AsNoTracking().Where(d => d.Dealercode == dealerCode)
                .Select(d => d.State).FirstOrDefaultAsync();
            static string S(string? v) => new string((v ?? "").Where(char.IsLetter).ToArray()).ToUpperInvariant();
            return !string.IsNullOrWhiteSpace(dealerState) && S(dealerState) != S(customerState);
        }

        private static (decimal Cgst, decimal Sgst, decimal Igst) Gst(decimal? cgst, decimal? sgst, decimal? igst, bool inter)
        {
            decimal c = cgst ?? 0, s = sgst ?? 0, i = igst ?? 0;
            if (inter) return (0, 0, i > 0 ? i : c + s);
            if (c == 0 && s == 0 && i > 0) return (Math.Round(i / 2, 2), Math.Round(i / 2, 2), 0);
            return (c, s, 0);
        }

        // ------------------------------------------------------------------------------------------------------------
        // 02.01.2027 labour of the vehicle's MODEL only (Labour Rate Master model-wise Oemmodelname / part-wise ModelName).
        // A labour row matches when every word of its model name is in the vehicle's OEM model name / short name /
        // model ("RUV Max" matches "RUV 350 MAX Astro Blue Black", "RUV EX" does not). A row without a model name fits
        // every model. Vehicle model unknown = no filter.
        // ------------------------------------------------------------------------------------------------------------
        private static HashSet<string> Words(string? v) =>
            new((v ?? "").ToUpperInvariant().Split(new[] { ' ', '-', '_', '/', '(', ')', ',', '.' }, StringSplitOptions.RemoveEmptyEntries));

        private async Task<Func<string?, bool>> ModelFilterAsync(int? oemModelId, string? modelName)
        {
            var names = new List<string>();
            if (!string.IsNullOrWhiteSpace(modelName)) names.Add(modelName);
            if (oemModelId.HasValue && oemModelId.Value > 0)
            {
                var m = await _context.OemmodelMasters.AsNoTracking().Where(x => x.Id == oemModelId.Value)
                    .Select(x => new { x.ModelName, x.ModelShortName }).FirstOrDefaultAsync();
                if (!string.IsNullOrWhiteSpace(m?.ModelName)) names.Add(m!.ModelName!);
                if (!string.IsNullOrWhiteSpace(m?.ModelShortName)) names.Add(m!.ModelShortName!);
            }
            if (names.Count == 0) return _ => true;
            var vehicleWords = names.Select(Words).ToList();
            return labourModel =>
            {
                var w = Words(labourModel);
                return w.Count == 0 || vehicleWords.Any(v => w.All(v.Contains));
            };
        }

        public Task<List<PartSearchResultViewModel>> SearchPartsAsync(string query, int maxResults, string? dealerCode, string? customerState)
            => SearchPartsAsync(query, maxResults, dealerCode, customerState, null, null);

        public Task<List<LabourSearchResultViewModel>> SearchLabourAsync(string query, int maxResults, string? dealerCode, string? customerState)
            => SearchLabourAsync(query, maxResults, dealerCode, customerState, null, null);

        public async Task<List<PartSearchResultViewModel>> SearchPartsAsync(string query, int maxResults, string? dealerCode, string? customerState, int? oemModelId, string? modelName)
        {
            var fitsModel = await ModelFilterAsync(oemModelId, modelName);
            var take = Math.Clamp(maxResults, 1, 200);
            var q = (query ?? "").Trim();
            var dc = string.IsNullOrWhiteSpace(dealerCode) ? null : dealerCode.Trim();
            var inter = await IsInterStateAsync(dc, customerState);

            var items = _context.ItemMasters.AsNoTracking()
                .Where(x => x.Grpidno == 1 && x.Status && (x.DealerCode == null || x.DealerCode == dc));
            if (!string.IsNullOrWhiteSpace(q))
                items = items.Where(x => x.Itemcode.Contains(q) || x.Itemname.Contains(q) || x.Itemdesc.Contains(q));

            var rows = await items
                .OrderBy(x => q != "" && x.Itemcode.StartsWith(q) ? 0 : 1).ThenBy(x => x.Itemcode)
                .Select(x => new { x.Itemcode, x.Itemname, x.Itemdesc, x.Hsncode, x.Custprice, x.Cgst, x.Sgst, x.Igst, x.DealerCode })
                .Take(take * 2)
                .ToListAsync();
            // one row per item code - the dealer's own item wins over the common one
            var parts = rows.GroupBy(x => x.Itemcode.Trim(), StringComparer.OrdinalIgnoreCase)
                .Select(g => g.OrderByDescending(x => x.DealerCode != null).First())
                .Take(take).ToList();

            // 02.01.2027 linked labour = Labour Rate Master (part-wise) rows of the part, as before the Item Master
            // change: ANY dealer's row counts (the dealer's own row wins) - the dealer filter dropped the links
            var codes = parts.Select(p => p.Itemcode.Trim()).ToList();
            var links = await _context.PartWiseLabourMasters.AsNoTracking()
                .Where(x => x.IsActive != false && x.PartCode != null && x.LabourCode != null && codes.Contains(x.PartCode))
                .Select(x => new { x.PartCode, x.LabourCode, x.LabourName, x.LabourRate, x.Cgst, x.Sgst, x.Igst, x.DealerCode, x.Hsncode, x.ModelName })
                .ToListAsync();
            links = links.Where(l => fitsModel(l.ModelName)).ToList();   // 02.01.2027 vehicle's model only

            return parts.Select(p =>
            {
                var g = Gst(p.Cgst, p.Sgst, p.Igst, inter);
                var mine = links.Where(l => string.Equals(l.PartCode?.Trim(), p.Itemcode.Trim(), StringComparison.OrdinalIgnoreCase))
                                .OrderByDescending(l => dc != null && l.DealerCode == dc).ThenBy(l => string.IsNullOrEmpty(l.DealerCode) ? 0 : 1)
                                .ToList();
                var link = mine.FirstOrDefault();
                var all = mine.GroupBy(l => l.LabourCode!.Trim(), StringComparer.OrdinalIgnoreCase).Select(gr => gr.First())
                    .Select(l =>
                    {
                        var t = Gst(l.Cgst, l.Sgst, l.Igst, inter);
                        return new LinkedLabourViewModel
                        {
                            LabourCode = l.LabourCode!.Trim(), LabourDescription = l.LabourName, Rate = l.LabourRate ?? 0,
                            CgstPercent = t.Cgst, SgstPercent = t.Sgst, IgstPercent = t.Igst, HsnCode = l.Hsncode
                        };
                    }).ToList();
                var lg = link == null ? (0m, 0m, 0m) : Gst(link.Cgst, link.Sgst, link.Igst, inter);
                return new PartSearchResultViewModel
                {
                    ItemCode = p.Itemcode.Trim(),
                    ItemName = p.Itemname,
                    // the Item Master description (Itemdesc); the name when it has none
                    ItemDescription = string.IsNullOrWhiteSpace(p.Itemdesc) ? p.Itemname : p.Itemdesc,
                    HsnCode = p.Hsncode,
                    Rate = p.Custprice,
                    CgstPercent = g.Cgst, SgstPercent = g.Sgst, IgstPercent = g.Igst,
                    LinkedLabourCode = link?.LabourCode,
                    LinkedLabourDescription = link?.LabourName,
                    LinkedLabourRate = link?.LabourRate,
                    LinkedLabourCgstPercent = link == null ? null : lg.Item1,
                    LinkedLabourSgstPercent = link == null ? null : lg.Item2,
                    LinkedLabourIgstPercent = link == null ? null : lg.Item3,
                    LinkedLabours = all
                };
            }).ToList();
        }

        public async Task<List<LabourSearchResultViewModel>> SearchLabourAsync(string query, int maxResults, string? dealerCode, string? customerState, int? oemModelId, string? modelName)
        {
            var fitsModel = await ModelFilterAsync(oemModelId, modelName);
            var take = Math.Clamp(maxResults, 1, 200);
            var q = (query ?? "").Trim();
            var dc = string.IsNullOrWhiteSpace(dealerCode) ? null : dealerCode.Trim();
            var inter = await IsInterStateAsync(dc, customerState);

            var model = _context.LabourMasters.AsNoTracking().Where(x => x.IsLabourActive != false && x.LabourCode != null);
            if (!string.IsNullOrWhiteSpace(q))
                model = model.Where(x => x.LabourCode!.Contains(q) || (x.LabourDescription != null && x.LabourDescription.Contains(q)));
            var modelRows = await model.OrderBy(x => x.LabourCode)
                .Select(x => new { Code = x.LabourCode!, Name = x.LabourDescription, Rate = x.LabourRate, x.Cgst, x.Sgst, x.Igst, x.Hsncode, Model = x.Oemmodelname })
                .Take(take * 10).ToListAsync();
            modelRows = modelRows.Where(x => fitsModel(x.Model)).Take(take).ToList();   // 02.01.2027 vehicle's model only

            var part = _context.PartWiseLabourMasters.AsNoTracking()
                .Where(x => x.IsActive != false && x.LabourCode != null && (x.DealerCode == null || x.DealerCode == dc));
            if (!string.IsNullOrWhiteSpace(q))
                part = part.Where(x => x.LabourCode!.Contains(q) || (x.LabourName != null && x.LabourName.Contains(q)));
            var partRows = await part.OrderBy(x => x.LabourCode)
                .Select(x => new { Code = x.LabourCode!, Name = x.LabourName, Rate = x.LabourRate, x.Cgst, x.Sgst, x.Igst, x.Hsncode, Model = x.ModelName })
                .Take(take * 10).ToListAsync();
            partRows = partRows.Where(x => fitsModel(x.Model)).Take(take).ToList();   // 02.01.2027 vehicle's model only

            var result = new List<LabourSearchResultViewModel>();
            var seen = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            void Add(string code, string? name, decimal? rate, decimal? c, decimal? s, decimal? i, string? hsn, string source)
            {
                if (!seen.Add(code.Trim())) return;
                var g = Gst(c, s, i, inter);
                result.Add(new LabourSearchResultViewModel
                {
                    LabourCode = code.Trim(), LabourDescription = name, Rate = rate ?? 0, HsnCode = hsn, Source = source,
                    CgstPercent = g.Cgst, SgstPercent = g.Sgst, IgstPercent = g.Igst
                });
            }
            foreach (var r in modelRows) Add(r.Code, r.Name, r.Rate, r.Cgst, r.Sgst, r.Igst, r.Hsncode, "Model-wise");
            foreach (var r in partRows) Add(r.Code, r.Name, r.Rate, r.Cgst, r.Sgst, r.Igst, r.Hsncode, "Part-wise");
            return result
                .OrderBy(x => q != "" && x.LabourCode!.StartsWith(q, StringComparison.OrdinalIgnoreCase) ? 0 : 1)
                .ThenBy(x => x.LabourCode).Take(take).ToList();
        }

        public async Task<List<string>> GetEstimationNumbersAsync(string? dealerCode)
        {
            try
            {
                var query = _context.EstimateHeaders
                    .AsNoTracking()
                    .Where(x => !x.IsDeleted && x.EstimationNo != null);

                if (!string.IsNullOrWhiteSpace(dealerCode))
                    query = query.Where(x => x.DealerCode == dealerCode);

                return await query
                    .OrderByDescending(x => x.Id)
                    .Select(x => x.EstimationNo!)
                    .ToListAsync();
            }
            catch
            {
                throw;
            }
        }

        public async Task<EstimatePrintViewModel?> GetEstimatePrintDataAsync(int id)
        {
            try
            {
                var header = await _context.EstimateHeaders
                    .Include(x => x.EstimateDetails)
                    .FirstOrDefaultAsync(x => x.Id == id && !x.IsDeleted);

                if (header == null) return null;

                var dealer = await _context.DealerMasters
                    .AsNoTracking()
                    .FirstOrDefaultAsync(x => x.Dealercode == header.DealerCode);

                var jobTypeName = await GetJobTypeNameAsync(header.JobTypeId);

                // Insurance party has no name stored on EstimateHeader itself
                // (only the FK) — resolve it here since the PDF is generated
                // entirely server-side.
                var insuranceParty = await GetLedgerNameAsync(header.InsuranceId);

                var partCodes = header.EstimateDetails
                    .Where(detail => detail.ItemType.Equals("Part", StringComparison.OrdinalIgnoreCase) &&
                                     !string.IsNullOrWhiteSpace(detail.ItemCode))
                    .Select(detail => detail.ItemCode!)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
                var partMetadata = new Dictionary<string, (string? HsnCode, decimal? Mrp)>(
                    StringComparer.OrdinalIgnoreCase);
                var partHsnFallback = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
                if (partCodes.Count > 0)
                {
                    var itemRows = await _context.ItemMasters
                        .AsNoTracking()
                        .Where(item => item.DealerCode == header.DealerCode &&
                                       partCodes.Contains(item.Itemcode))
                        .Select(item => new { item.Itemcode, item.Hsncode, item.Custprice })
                        .ToListAsync();
                    partMetadata = itemRows
                        .GroupBy(item => item.Itemcode, StringComparer.OrdinalIgnoreCase)
                        .ToDictionary(
                            group => group.Key,
                            group => ((string?)group.First().Hsncode, (decimal?)group.First().Custprice),
                            StringComparer.OrdinalIgnoreCase);

                    var partWiseRows = await _context.PartWiseLabourMasters
                        .AsNoTracking()
                        .Where(item => item.PartCode != null &&
                                       partCodes.Contains(item.PartCode) &&
                                       (item.DealerCode == header.DealerCode || item.DealerCode == null))
                        .Select(item => new { item.PartCode, item.DealerCode, item.Hsncode })
                        .ToListAsync();
                    partHsnFallback = partWiseRows
                        .Where(item => item.PartCode != null)
                        .GroupBy(item => item.PartCode!, StringComparer.OrdinalIgnoreCase)
                        .ToDictionary(
                            group => group.Key,
                            group => group
                                .OrderByDescending(item => string.Equals(
                                    item.DealerCode,
                                    header.DealerCode,
                                    StringComparison.OrdinalIgnoreCase))
                                .First()
                                .Hsncode,
                            StringComparer.OrdinalIgnoreCase);
                }

                var labourCodes = header.EstimateDetails
                    .Where(detail => detail.ItemType.Equals("Labour", StringComparison.OrdinalIgnoreCase) &&
                                     !string.IsNullOrWhiteSpace(detail.ItemCode))
                    .Select(detail => detail.ItemCode!)
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .ToList();
                var labourHsnByCode = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
                if (labourCodes.Count > 0)
                {
                    var labourRows = await _context.LabourMasters
                        .AsNoTracking()
                        .Where(labour => labour.LabourCode != null &&
                                         labourCodes.Contains(labour.LabourCode))
                        .Select(labour => new { labour.LabourCode, labour.Hsncode })
                        .ToListAsync();
                    labourHsnByCode = labourRows
                        .Where(labour => labour.LabourCode != null)
                        .GroupBy(labour => labour.LabourCode!, StringComparer.OrdinalIgnoreCase)
                        .ToDictionary(
                            group => group.Key,
                            group => group.First().Hsncode,
                            StringComparer.OrdinalIgnoreCase);
                }

                var lines = header.EstimateDetails.Select(d => new EstimatePrintLineViewModel
                {
                    ItemType = d.ItemType,
                    ItemCode = d.ItemCode,
                    ItemDescription = d.ItemDescription,
                    HsnCode = d.ItemType.Equals("Part", StringComparison.OrdinalIgnoreCase)
                        ? (partMetadata.TryGetValue(d.ItemCode ?? string.Empty, out var itemInfo)
                            ? itemInfo.HsnCode
                            : partHsnFallback.TryGetValue(d.ItemCode ?? string.Empty, out var partHsn)
                                ? partHsn
                                : null)
                        : labourHsnByCode.TryGetValue(d.ItemCode ?? string.Empty, out var labourHsn)
                            ? labourHsn
                            : null,
                    Mrp = d.ItemType.Equals("Part", StringComparison.OrdinalIgnoreCase) &&
                          partMetadata.TryGetValue(d.ItemCode ?? string.Empty, out var partInfo)
                        ? partInfo.Mrp
                        : d.Rate,
                    Qty = d.Qty,
                    Rate = d.Rate,
                    DiscountPercent = d.DiscountPercent,
                    CgstPercent = d.CgstPercent,
                    CgstAmount = d.CgstAmount,
                    SgstPercent = d.SgstPercent,
                    SgstAmount = d.SgstAmount,
                    IgstPercent = d.IgstPercent,
                    IgstAmount = d.IgstAmount,
                    Amount = d.Amount,
                    IssueType = string.IsNullOrWhiteSpace(d.IssueType) ? "Paid" : d.IssueType,
                    // 02.01.2027 FOC = free of charge: taxable 0
                    TaxableAmount = string.Equals(d.IssueType?.Trim(), "FOC", StringComparison.OrdinalIgnoreCase)
                        ? 0 : Math.Round(d.Qty * d.Rate - d.DiscountAmount, 2)
                }).ToList();

                // 02.01.2027 FOC = free of charge: no GST / amount on the print (also for lines saved before this rule)
                foreach (var l in lines.Where(x => string.Equals(x.IssueType?.Trim(), "FOC", StringComparison.OrdinalIgnoreCase)))
                {
                    l.CgstAmount = 0; l.SgstAmount = 0; l.IgstAmount = 0; l.TaxableAmount = 0; l.Amount = 0;
                }

                var parts = lines.Where(x => x.ItemType == "Part").ToList();
                var labour = lines.Where(x => x.ItemType == "Labour").ToList();
                var jobCardLookup = await GetJobCardNoLookupAsync(new List<int> { header.Id });
                var jobCardNo = jobCardLookup.TryGetValue(header.Id, out var jobCard) ? jobCard.JobNo : null;

                // 02.01.2027 no insurance on the estimate: print the vehicle's insurance (VDN form / Vehicle Info Update)
                string? insNo = header.PolicyNo; DateTime? insTill = header.InsValidTill;
                if (string.IsNullOrWhiteSpace(insuranceParty) && string.IsNullOrWhiteSpace(insNo) && insTill == null
                    && !string.IsNullOrWhiteSpace(header.ChassisNo))
                {
                    var live = await DMS_BAPL_Data.Helpers.VehicleMasterHelper.GetInsuranceAsync(_context, new[] { header.ChassisNo });
                    if (live.TryGetValue(DMS_BAPL_Data.Helpers.VehicleMasterHelper.Key(header.ChassisNo), out var li))
                    {
                        insuranceParty = li.InsuranceCompany;
                        insNo = li.InsNo;
                        insTill = li.InsExpDate;
                    }
                }

                return new EstimatePrintViewModel
                {
                    DealerCode = header.DealerCode,
                    DealerName = dealer?.Compname,
                    DealerAddress = dealer != null
                        ? $"{dealer.Adress1} {dealer.Adress2}, {dealer.City}, {dealer.State} - {dealer.Pin}".Trim()
                        : null,
                    DealerPhone = string.IsNullOrWhiteSpace(dealer?.PhoneOff) ? dealer?.Mobile : dealer?.PhoneOff,
                    DealerEmail = dealer?.Email,
                    DealerGstin = dealer?.CompgstinNo,
                    DealerPan = dealer?.Pan,
                    DealerTradeCertNo = dealer?.TradCert,
                    DealerState = dealer?.State,

                    EstimationNo = header.EstimationNo,
                    JobCardNo = jobCardNo,
                    EstimateDate = header.EstimateDate,
                    ChassisNo = header.ChassisNo,
                    Kms = header.Kms,
                    JobTypeName = jobTypeName,

                    // ── Insurance ──
                    InsuranceParty = insuranceParty,
                    InsDescription = header.InsDescription,
                    SurveyorName = header.SurveyorName,
                    ContactNumber = header.ContactNumber,
                    PolicyNo = insNo,
                    InsValidTill = insTill,
                    ZeroDepo = header.ZeroDepo,

                    CustomerName = header.CustomerName,
                    CustomerMobile = header.CustomerMobile,
                    CustomerAddress = header.CustomerAddress,
                    CustomerCity = header.CustomerCity,
                    CustomerState = header.CustomerState,
                    CustomerPin = header.CustomerPin,
                    CustomerEmail = header.CustomerEmail,

                    Parts = parts,
                    Labour = labour,
                    TotalPartsAmount = parts.Sum(x => x.Amount),
                    TotalLabourAmount = labour.Sum(x => x.Amount),
                    GrandTotal = lines.Sum(x => x.Amount)
                };
            }
            catch
            {
                throw;
            }
        }
    }
}