using System.ComponentModel.DataAnnotations;

namespace DMS_BAPL_Utils.ViewModels;

/// <summary>Filters the item ledger by date range, optional item and location, and the logged-in dealer scope.</summary>
public sealed record ItemLedgerFilterViewModel
{
    public DateTimeOffset? FromDate { get; init; }

    public DateTimeOffset? ToDate { get; init; }

    [MaxLength(100)]
    public string? ItemCode { get; init; }

    [MaxLength(100)]
    public string? LocationCode { get; init; }

    [MaxLength(100)]
    public string? LocationDealerCode { get; init; }

    [MaxLength(4000)]
    public string? DealerCode { get; init; }
}

/// <summary>One inventory movement and its resulting item balance.</summary>
public sealed record ItemLedgerEntryViewModel(
    int Id,
    DateTimeOffset TransactionDate,
    string ItemCode,
    string ItemDescription,
    string Description,
    string Type,
    string? DocumentNumber,
    string? DealerCode,
    string? LocationCode,
    string? LocationName,
    decimal Inwards,
    decimal Outwards,
    decimal Balance,
    decimal ItemRate,
    decimal Mrp);
