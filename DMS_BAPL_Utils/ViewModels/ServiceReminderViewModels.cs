namespace DMS_BAPL_Utils.ViewModels;

/// <summary>Filters and paging options for a service reminder report.</summary>
public sealed record ServiceReminderQuery
{
    /// <summary>Inclusive start of the due-date range.</summary>
    public DateTime? FromDate { get; init; }
    /// <summary>Inclusive end of the due-date range.</summary>
    public DateTime? ToDate { get; init; }
    /// <summary>Optional dealer code. Non-admin dealer scope is always derived from the token.</summary>
    public string? DealerCode { get; init; }
    /// <summary>Optional exact chassis number filter for the legacy archive.</summary>
    public string? ChassisNo { get; init; }
    /// <summary>Optional status filter for the current DMS reminder report.</summary>
    public string? Status { get; init; }
    /// <summary>One-based result page.</summary>
    public int Page { get; init; } = 1;
    /// <summary>Number of rows per page.</summary>
    public int PageSize { get; init; } = 50;
}

/// <summary>A service reminder returned by either the legacy archive or current DMS report.</summary>
public sealed record ServiceReminderRow(
    string DealerCode,
    string DealerName,
    string? Zone,
    string? State,
    string? City,
    string ChassisNo,
    DateTime? InvoiceDate,
    string? CustomerName,
    string? MobileNo,
    string? Email,
    string? Address,
    string? ServiceHead,
    string? ServiceType,
    int? Sequence,
    DateTime? DueDate,
    DateTime? ServiceDate,
    string? Status,
    string? ServicingDealer,
    decimal? OdoReading,
    DateTime? LastDmsServiceDate);

/// <summary>A paged response from a service reminder report.</summary>
public sealed record ServiceReminderPage(
    bool HasMore,
    int Page,
    int PageSize,
    IReadOnlyList<ServiceReminderRow> Rows);

/// <summary>A dealer available in the Admin / SuperAdmin dealer filter.</summary>
public sealed record ServiceReminderDealer(string DealerCode, string DealerName);

/// <summary>Summary of a legacy workbook import.</summary>
public sealed record ServiceReminderImportResult(int Processed, int InsertedOrUpdated);
