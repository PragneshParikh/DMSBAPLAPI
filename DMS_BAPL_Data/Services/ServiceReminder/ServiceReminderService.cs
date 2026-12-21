using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using DMS_BAPL_Data.Helpers;
using DMS_BAPL_Utils.ViewModels;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Configuration;

namespace DMS_BAPL_Data.Services.ServiceReminder;

public sealed class ServiceReminderService : IServiceReminderService
{
    private const string Table = "dbo.DMS_OldServiceReminder";
    private const int BatchSize = 5000;
    private static readonly DateTime CutoverDate = new(2026, 12, 1);
    private readonly IConfiguration _configuration;

    private static readonly string[] Fields =
    [
        "DealerName", "DealerCode", "Zone", "State", "City", "ChassisNo", "InvoiceDate",
        "CustomerName", "MobileNo", "Email", "Address", "ServiceHead", "ServiceType",
        "Sequence", "DueDate", "ServiceDate", "Status", "ServicingDealer", "OdoReading"
    ];

    public ServiceReminderService(IConfiguration configuration) => _configuration = configuration;

    private SqlConnection CreateConnection()
    {
        var connectionString = _configuration.GetConnectionString("DefaultConnection");
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException("The DefaultConnection connection string is not configured.");
        return new SqlConnection(connectionString);
    }

    public async Task<ServiceReminderPage> GetOldRemindersAsync(
        ServiceReminderQuery query, string? dealerCode, CancellationToken cancellationToken)
    {
        ValidateQuery(query);
        var (dealerSql, dealerParams) = DealerFilter(dealerCode, "r.DealerCode");
        var (saleDealerSql, saleDealerParams) = DealerFilter(dealerCode, "source.DealerCode", "saleDealer");
        var chassisSql = string.IsNullOrWhiteSpace(query.ChassisNo) ? "" : "AND r.ChassisNo = @chassisNo ";
        var saleChassisSql = string.IsNullOrWhiteSpace(query.ChassisNo) ? "" : "AND source.ChassisNo = @chassisNo ";
        var cte = $"""
            WITH LatestScheduleDates AS
            (
                SELECT OemmodelId, MAX(EffectiveDate) AS EffectiveDate
                FROM dbo.ModelwiseServiceSchedule
                GROUP BY OemmodelId
            ),
            LatestSchedules AS
            (
                SELECT sch.*,
                       ROW_NUMBER() OVER
                       (
                           PARTITION BY sch.OemmodelId, sch.Seqno
                           ORDER BY sch.Id
                       ) AS SequenceRow
                FROM dbo.ModelwiseServiceSchedule sch
                INNER JOIN LatestScheduleDates latest
                    ON latest.OemmodelId = sch.OemmodelId
                   AND
                   (
                       sch.EffectiveDate = latest.EffectiveDate
                       OR (sch.EffectiveDate IS NULL AND latest.EffectiveDate IS NULL)
                   )
                WHERE sch.Seqno IS NOT NULL
            ),
            LegacyScheduledReminders AS
            (
                SELECT
                    sale.DealerCode,
                    COALESCE(sale.DealerName, sale.DealerCode) AS DealerName,
                    CAST(NULL AS nvarchar(100)) AS Zone,
                    sale.State,
                    sale.City,
                    sale.ChassisNo,
                    sale.InvoiceDate,
                    sale.SoldTo AS CustomerName,
                    sale.CusMob AS MobileNo,
                    sale.PartyEmail AS Email,
                    COALESCE(NULLIF(sale.Address1, N''), sale.Address2) AS Address,
                    sh.ServiceHeadName AS ServiceHead,
                    st.ServiceTypeName AS ServiceType,
                    sch.Seqno AS Sequence,
                    CAST(DATEADD(DAY, sch.DaysFrom, CAST(sale.InvoiceDate AS date)) AS date) AS DueDate,
                    CAST(NULL AS date) AS ServiceDate,
                    CASE
                        WHEN DATEADD(DAY, sch.DaysFrom + 15, CAST(sale.InvoiceDate AS date)) < CAST(GETDATE() AS date) THEN N'Lapsed'
                        ELSE N'Upcoming'
                    END AS Status,
                    sale.DealerName AS ServicingDealer,
                    CAST(NULL AS decimal(18, 2)) AS OdoReading,
                    CAST(NULL AS date) AS LastDmsServiceDate
                FROM
                (
                    SELECT source.*,
                           ROW_NUMBER() OVER
                           (
                               PARTITION BY UPPER(LTRIM(RTRIM(source.ChassisNo)))
                               ORDER BY source.InvoiceDate DESC, source.Id DESC
                           ) AS SaleRow
                    FROM dbo.DMS_VehicleSales source
                    WHERE source.ChassisNo IS NOT NULL
                      AND source.InvoiceDate IS NOT NULL
                      AND source.InvoiceDate < @cutoverDate
                      {saleChassisSql}
                      {saleDealerSql}
                ) sale
                INNER JOIN dbo.OemmodelMaster om
                    ON UPPER(LTRIM(RTRIM(om.ModelName))) = UPPER(LTRIM(RTRIM(sale.OEMModel)))
                INNER JOIN LatestSchedules sch
                    ON sch.OemmodelId = om.Id
                   AND sch.SequenceRow = 1
                INNER JOIN dbo.ServiceHead sh ON sh.Id = sch.ServiceHead
                INNER JOIN dbo.ServiceType st ON st.Id = sch.ServiceType
                WHERE sale.SaleRow = 1
                  AND DATEADD(DAY, sch.DaysFrom, CAST(sale.InvoiceDate AS date)) >= @fromDate
                  AND DATEADD(DAY, sch.DaysFrom, CAST(sale.InvoiceDate AS date)) < @toDate
                  AND DATEADD(DAY, sch.DaysFrom, CAST(sale.InvoiceDate AS date)) < @cutoverDate
                  AND NOT EXISTS
                  (
                      SELECT 1
                      FROM {Table} imported
                      WHERE imported.ChassisNo = sale.ChassisNo
                        AND imported.Sequence = sch.Seqno
                  )
            ),
            AllReminders AS
            (
                SELECT DealerCode, DealerName, Zone, State, City, ChassisNo, InvoiceDate, CustomerName,
                       MobileNo, Email, Address, ServiceHead, ServiceType, Sequence, DueDate, ServiceDate,
                       Status, ServicingDealer, OdoReading, CAST(NULL AS date) AS LastDmsServiceDate,
                       CAST(0 AS bit) AS IsGenerated
                FROM {Table}
                UNION ALL
                SELECT DealerCode, DealerName, Zone, State, City, ChassisNo, InvoiceDate, CustomerName,
                       MobileNo, Email, Address, ServiceHead, ServiceType, Sequence, DueDate, ServiceDate,
                       Status, ServicingDealer, OdoReading, LastDmsServiceDate, CAST(1 AS bit) AS IsGenerated
                FROM LegacyScheduledReminders
            )
            """;
        var where = $"WHERE r.DueDate >= @fromDate AND r.DueDate < @toDate " +
                    "AND r.DueDate < @cutoverDate " +
                    chassisSql + dealerSql;
        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);

        long total = 0;
        var rows = new List<ServiceReminderRow>();
        var offset = (query.Page - 1) * query.PageSize;
        await using (var command = new SqlCommand(
            $"""
            {cte},
            PagedReminders AS
            (
                SELECT r.*, COUNT_BIG(*) OVER() AS Total
                FROM AllReminders r
                {where}
                ORDER BY r.DealerCode, r.ChassisNo, r.Sequence, r.DueDate
                OFFSET @offset ROWS FETCH NEXT @pageSize ROWS ONLY
            )
            SELECT p.DealerCode, p.DealerName, p.Zone, p.State, p.City, p.ChassisNo, p.InvoiceDate, p.CustomerName,
                   p.MobileNo, p.Email, p.Address, p.ServiceHead, p.ServiceType, p.Sequence, p.DueDate,
                   CASE WHEN p.IsGenerated = 1 AND completed.ServiceDate IS NOT NULL
                        THEN completed.ServiceDate ELSE p.ServiceDate END AS ServiceDate,
                   CASE WHEN p.IsGenerated = 1 AND completed.ServiceDate IS NOT NULL
                        THEN N'Availed' ELSE p.Status END AS Status,
                   CASE WHEN p.IsGenerated = 1
                        THEN COALESCE(completed.ServicingDealer, p.ServicingDealer) ELSE p.ServicingDealer END AS ServicingDealer,
                   CASE WHEN p.IsGenerated = 1
                        THEN COALESCE(completed.OdoReading, p.OdoReading) ELSE p.OdoReading END AS OdoReading,
                   p.LastDmsServiceDate,
                   p.Total
            FROM PagedReminders p
            OUTER APPLY
            (
                SELECT TOP (1)
                    CAST(history.JobDate AS date) AS ServiceDate,
                    history.CompName AS ServicingDealer,
                    TRY_CONVERT(decimal(18, 2), history.KMS) AS OdoReading
                FROM dbo.DMS_ServiceHistory history
                WHERE p.IsGenerated = 1
                  AND history.ChassisNo = p.ChassisNo
                  AND history.JobType = p.ServiceType
                ORDER BY history.JobDate DESC, history.Id DESC
            ) completed
            ORDER BY p.DealerCode, p.ChassisNo, p.Sequence, p.DueDate;
            """, connection)
        {
            CommandTimeout = 120
        })
        {
            AddDateParameters(command, query);
            AddChassisParameter(command, query);
            command.Parameters.Add("@cutoverDate", SqlDbType.Date).Value = CutoverDate;
            command.Parameters.AddRange(Clone(dealerParams));
            command.Parameters.AddRange(Clone(saleDealerParams));
            command.Parameters.Add("@offset", SqlDbType.Int).Value = offset;
            command.Parameters.Add("@pageSize", SqlDbType.Int).Value = query.PageSize;
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
            {
                if (rows.Count == 0)
                    total = reader.GetInt64(reader.GetOrdinal("Total"));
                rows.Add(ReadRow(reader));
            }
        }

        if (rows.Count == 0 && offset > 0)
        {
            await using var count = new SqlCommand(
                $"{cte} SELECT COUNT_BIG(*) FROM AllReminders r {where};", connection)
            {
                CommandTimeout = 120
            };
            AddDateParameters(count, query);
            AddChassisParameter(count, query);
            count.Parameters.Add("@cutoverDate", SqlDbType.Date).Value = CutoverDate;
            count.Parameters.AddRange(Clone(dealerParams));
            count.Parameters.AddRange(Clone(saleDealerParams));
            total = Convert.ToInt64(await count.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture);
        }

        return new ServiceReminderPage(total, query.Page, query.PageSize, rows);
    }

    public async Task<IReadOnlyList<string>> SearchOldChassisAsync(
        string term, string? dealerCode, CancellationToken cancellationToken)
    {
        var search = term?.Trim() ?? string.Empty;
        if (search.Length < 2)
            throw new ArgumentException("Enter at least two characters to search chassis numbers.");
        if (search.Length > 50)
            throw new ArgumentException("Chassis search cannot exceed 50 characters.");

        var (dealerSql, dealerParams) = DealerFilter(dealerCode, "r.DealerCode");
        var pattern = search.Replace("~", "~~")
            .Replace("%", "~%")
            .Replace("_", "~_")
            .Replace("[", "~[") + "%";
        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);
        await using var command = new SqlCommand(
            $"""
            SELECT DISTINCT TOP (20) r.ChassisNo
            FROM
            (
                SELECT ChassisNo, DealerCode
                FROM {Table}
                UNION
                SELECT sale.ChassisNo, sale.DealerCode
                FROM dbo.DMS_VehicleSales sale
                INNER JOIN dbo.OemmodelMaster om
                    ON UPPER(LTRIM(RTRIM(om.ModelName))) = UPPER(LTRIM(RTRIM(sale.OEMModel)))
                WHERE sale.ChassisNo IS NOT NULL
                  AND sale.InvoiceDate < @cutoverDate
                  AND EXISTS
                  (
                      SELECT 1
                      FROM dbo.ModelwiseServiceSchedule sch
                      WHERE sch.OemmodelId = om.Id
                        AND
                        (
                            sch.EffectiveDate =
                            (
                                SELECT MAX(latest.EffectiveDate)
                                FROM dbo.ModelwiseServiceSchedule latest
                                WHERE latest.OemmodelId = om.Id
                            )
                            OR
                            (
                                sch.EffectiveDate IS NULL
                                AND NOT EXISTS
                                (
                                    SELECT 1
                                    FROM dbo.ModelwiseServiceSchedule dated
                                    WHERE dated.OemmodelId = om.Id
                                      AND dated.EffectiveDate IS NOT NULL
                                )
                            )
                        )
                        AND DATEADD(DAY, sch.DaysFrom, CAST(sale.InvoiceDate AS date)) < @cutoverDate
                  )
            ) r
            WHERE r.ChassisNo LIKE @search ESCAPE N'~'
            {dealerSql}
            ORDER BY r.ChassisNo;
            """, connection);
        command.Parameters.Add("@search", SqlDbType.NVarChar, Math.Min(101, pattern.Length)).Value = pattern;
        command.Parameters.Add("@cutoverDate", SqlDbType.Date).Value = CutoverDate;
        command.Parameters.AddRange(Clone(dealerParams));

        var chassisNumbers = new List<string>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
            chassisNumbers.Add(reader.GetString(0));
        return chassisNumbers;
    }

    public async Task<ServiceReminderPage> GetNewRemindersAsync(
        ServiceReminderQuery query, string? dealerCode, CancellationToken cancellationToken)
    {
        ValidateQuery(query);
        var (dmsDealerSql, dmsDealerParams) = DealerFilter(dealerCode, "h.DealerCode", "dmsDealer");
        var (legacyDealerSql, legacyDealerParams) = DealerFilter(dealerCode, "r.DealerCode", "legacyDealer");
        var (legacyDmsDealerSql, legacyDmsDealerParams) = DealerFilter(dealerCode, "source.DealerCode", "legacyDmsDealer");
        var cte = $"""
            WITH DmsReminders AS
            (
                SELECT
                    h.DealerCode,
                    COALESCE(dm.Compname, h.DealerCode) AS DealerName,
                    CAST(NULL AS nvarchar(100)) AS Zone,
                    dm.State,
                    dm.City,
                    c.ChassisNo,
                    h.SaleDate AS InvoiceDate,
                    COALESCE(jc.CustomerName, h.CustomerName, lm.LedgerName) AS CustomerName,
                    COALESCE(jc.CustomerMobile, lm.MobileNumber) AS MobileNo,
                    COALESCE(jc.Email, lm.EMail) AS Email,
                    COALESCE(jc.Address1, lm.Address) AS Address,
                    sh.ServiceHeadName AS ServiceHead,
                    st.ServiceTypeName AS ServiceType,
                    sch.Seqno AS Sequence,
                    CAST(DATEADD(DAY, sch.DaysFrom, CAST(h.SaleDate AS date)) AS date) AS DueDate,
                    CASE WHEN sch.Seqno <= COALESCE(completed.CompletedCount, 0)
                         THEN completed.LastJobDate ELSE CAST(NULL AS date) END AS ServiceDate,
                    CASE
                        WHEN sch.Seqno <= COALESCE(completed.CompletedCount, 0) THEN N'Availed'
                        WHEN DATEADD(DAY, sch.DaysFrom, CAST(h.SaleDate AS date)) < CAST(GETDATE() AS date) THEN N'Lapsed'
                        ELSE N'Upcoming'
                    END AS Status,
                    dm.Compname AS ServicingDealer,
                    CAST(completed.MaxVehicleKms AS decimal(18, 2)) AS OdoReading,
                    completed.LastJobDate AS LastDmsServiceDate
                FROM dbo.VehicleSaleBillHeader h
                INNER JOIN dbo.VehicleSaleBillDetails c ON c.VehicleSaleBillId = h.Id
                LEFT JOIN dbo.DealerMaster dm ON dm.Dealercode = h.DealerCode
                LEFT JOIN dbo.LedgerMaster lm ON lm.Id = h.LedgerId
                OUTER APPLY
                (
                    SELECT TOP (1) cd.ItemCode
                    FROM dbo.ChassisDetails cd
                    WHERE cd.ChassisNo = c.ChassisNo
                    ORDER BY cd.Id DESC
                ) chassisItem
                INNER JOIN dbo.ItemMaster im
                    ON im.Itemcode = COALESCE(NULLIF(LTRIM(RTRIM(c.ItemCode)), N''),
                                               NULLIF(LTRIM(RTRIM(chassisItem.ItemCode)), N''))
                    OR
                    (
                        NULLIF(LTRIM(RTRIM(c.ItemCode)), N'') IS NULL
                        AND NULLIF(LTRIM(RTRIM(chassisItem.ItemCode)), N'') IS NULL
                        AND im.Itemname = c.ModelName
                    )
                INNER JOIN dbo.OemmodelMaster om
                    ON UPPER(LTRIM(RTRIM(om.ModelName))) = UPPER(LTRIM(RTRIM(im.Oemmodelname)))
                CROSS APPLY
                (
                    SELECT sch.*
                    FROM dbo.ModelwiseServiceSchedule sch
                    WHERE sch.OemmodelId = om.Id
                      AND
                      (
                          sch.EffectiveDate =
                          (
                              SELECT MAX(latest.EffectiveDate)
                              FROM dbo.ModelwiseServiceSchedule latest
                              WHERE latest.OemmodelId = om.Id
                          )
                          OR
                          (
                              sch.EffectiveDate IS NULL
                              AND NOT EXISTS
                              (
                                  SELECT 1
                                  FROM dbo.ModelwiseServiceSchedule dated
                                  WHERE dated.OemmodelId = om.Id
                                    AND dated.EffectiveDate IS NOT NULL
                              )
                          )
                      )
                      AND sch.Id =
                      (
                          SELECT MIN(firstSequence.Id)
                          FROM dbo.ModelwiseServiceSchedule firstSequence
                          WHERE firstSequence.OemmodelId = sch.OemmodelId
                            AND firstSequence.Seqno = sch.Seqno
                            AND
                            (
                                firstSequence.EffectiveDate = sch.EffectiveDate
                                OR (firstSequence.EffectiveDate IS NULL AND sch.EffectiveDate IS NULL)
                            )
                      )
                ) sch
                OUTER APPLY
                (
                    SELECT TOP (1)
                           jc.CustomerName,
                           jc.CustomerMobile,
                           jc.Email,
                           jc.Address1
                    FROM dbo.JobCardHeader jh
                    INNER JOIN dbo.JobCardCustomer jc ON jc.JobCardHeaderId = jh.Id
                    WHERE UPPER(LTRIM(RTRIM(jc.ChassisNo))) = UPPER(LTRIM(RTRIM(c.ChassisNo)))
                      AND ISNULL(jh.IsDelete, 0) = 0
                    ORDER BY jh.JobinDate DESC, jh.Id DESC
                ) jc
                OUTER APPLY
                (
                    SELECT
                        COALESCE(MAX(r.Sequence), 0) AS LegacyCompletedCount
                    FROM {Table} r
                    WHERE UPPER(LTRIM(RTRIM(r.ChassisNo))) = UPPER(LTRIM(RTRIM(c.ChassisNo)))
                      AND r.DealerCode = h.DealerCode
                      AND r.Status = N'Availed'
                      AND r.ServiceDate IS NOT NULL
                ) legacyCounts
                CROSS APPLY
                (
                    SELECT
                        CASE
                            WHEN legacyCounts.LegacyCompletedCount > completed.CountFromDms
                            THEN legacyCounts.LegacyCompletedCount
                            ELSE completed.CountFromDms
                        END AS CompletedCount,
                        completed.LastJobDate,
                        completed.MaxVehicleKms
                    FROM
                    (
                        SELECT
                            COUNT(*) AS CountFromDms,
                            CAST(MAX(jh.JobinDate) AS date) AS LastJobDate,
                            MAX(jh.Vehiclekms) AS MaxVehicleKms
                        FROM dbo.JobCardHeader jh
                        INNER JOIN dbo.JobCardCustomer jc ON jc.JobCardHeaderId = jh.Id
                        WHERE UPPER(LTRIM(RTRIM(jc.ChassisNo))) = UPPER(LTRIM(RTRIM(c.ChassisNo)))
                          AND jh.Jobtype <> 1
                          AND ISNULL(jh.IsDelete, 0) = 0
                    ) completed
                ) completed
                LEFT JOIN dbo.ServiceHead sh ON sh.Id = sch.ServiceHead
                LEFT JOIN dbo.ServiceType st ON st.Id = sch.ServiceType
                WHERE h.IsDeleted = 0
                  AND h.Status = N'Invoiced'
                  AND c.ChassisNo IS NOT NULL
                  AND (@chassisNo IS NULL OR c.ChassisNo = @chassisNo)
                  {dmsDealerSql}
            ),
            LegacyDmsReminders AS
            (
                SELECT
                    sale.DealerCode,
                    COALESCE(sale.DealerName, sale.DealerCode) AS DealerName,
                    CAST(NULL AS nvarchar(100)) AS Zone,
                    sale.State,
                    sale.City,
                    sale.ChassisNo,
                    sale.InvoiceDate,
                    sale.SoldTo AS CustomerName,
                    sale.CusMob AS MobileNo,
                    sale.PartyEmail AS Email,
                    COALESCE(NULLIF(sale.Address1, N''), sale.Address2) AS Address,
                    sh.ServiceHeadName AS ServiceHead,
                    st.ServiceTypeName AS ServiceType,
                    sch.Seqno AS Sequence,
                    CAST(DATEADD(DAY, sch.DaysFrom, CAST(sale.InvoiceDate AS date)) AS date) AS DueDate,
                    CASE WHEN sch.Seqno <= COALESCE(completed.CompletedCount, 0)
                         THEN completed.LastJobDate ELSE CAST(NULL AS date) END AS ServiceDate,
                    CASE
                        WHEN sch.Seqno <= COALESCE(completed.CompletedCount, 0) THEN N'Availed'
                        WHEN DATEADD(DAY, sch.DaysFrom, CAST(sale.InvoiceDate AS date)) < CAST(GETDATE() AS date) THEN N'Lapsed'
                        ELSE N'Upcoming'
                    END AS Status,
                    sale.DealerName AS ServicingDealer,
                    CAST(completed.MaxVehicleKms AS decimal(18, 2)) AS OdoReading,
                    completed.LastJobDate AS LastDmsServiceDate
                FROM
                (
                    SELECT source.*,
                           ROW_NUMBER() OVER
                           (
                               PARTITION BY UPPER(LTRIM(RTRIM(source.ChassisNo)))
                               ORDER BY source.InvoiceDate DESC, source.Id DESC
                           ) AS SaleRow
                    FROM dbo.DMS_VehicleSales source
                    WHERE source.ChassisNo IS NOT NULL
                      AND source.InvoiceDate IS NOT NULL
                      AND (@chassisNo IS NULL OR source.ChassisNo = @chassisNo)
                      {legacyDmsDealerSql}
                ) sale
                INNER JOIN dbo.OemmodelMaster om
                    ON UPPER(LTRIM(RTRIM(om.ModelName))) = UPPER(LTRIM(RTRIM(sale.OEMModel)))
                CROSS APPLY
                (
                    SELECT sch.*
                    FROM dbo.ModelwiseServiceSchedule sch
                    WHERE sch.OemmodelId = om.Id
                      AND
                      (
                          sch.EffectiveDate =
                          (
                              SELECT MAX(latest.EffectiveDate)
                              FROM dbo.ModelwiseServiceSchedule latest
                              WHERE latest.OemmodelId = om.Id
                          )
                          OR
                          (
                              sch.EffectiveDate IS NULL
                              AND NOT EXISTS
                              (
                                  SELECT 1
                                  FROM dbo.ModelwiseServiceSchedule dated
                                  WHERE dated.OemmodelId = om.Id
                                    AND dated.EffectiveDate IS NOT NULL
                              )
                          )
                      )
                      AND sch.Id =
                      (
                          SELECT MIN(firstSequence.Id)
                          FROM dbo.ModelwiseServiceSchedule firstSequence
                          WHERE firstSequence.OemmodelId = sch.OemmodelId
                            AND firstSequence.Seqno = sch.Seqno
                            AND
                            (
                                firstSequence.EffectiveDate = sch.EffectiveDate
                                OR (firstSequence.EffectiveDate IS NULL AND sch.EffectiveDate IS NULL)
                            )
                      )
                ) sch
                OUTER APPLY
                (
                    SELECT COALESCE(MAX(r.Sequence), 0) AS LegacyCompletedCount
                    FROM {Table} r
                    WHERE UPPER(LTRIM(RTRIM(r.ChassisNo))) = UPPER(LTRIM(RTRIM(sale.ChassisNo)))
                      AND r.DealerCode = sale.DealerCode
                      AND r.Status = N'Availed'
                      AND r.ServiceDate IS NOT NULL
                ) legacyCounts
                CROSS APPLY
                (
                    SELECT
                        CASE WHEN legacyCounts.LegacyCompletedCount > completed.CountFromDms
                             THEN legacyCounts.LegacyCompletedCount ELSE completed.CountFromDms END AS CompletedCount,
                        completed.LastJobDate,
                        completed.MaxVehicleKms
                    FROM
                    (
                        SELECT
                            COUNT(*) AS CountFromDms,
                            CAST(MAX(jh.JobinDate) AS date) AS LastJobDate,
                            MAX(jh.Vehiclekms) AS MaxVehicleKms
                        FROM dbo.JobCardHeader jh
                        INNER JOIN dbo.JobCardCustomer jc ON jc.JobCardHeaderId = jh.Id
                        WHERE UPPER(LTRIM(RTRIM(jc.ChassisNo))) = UPPER(LTRIM(RTRIM(sale.ChassisNo)))
                          AND jh.Jobtype <> 1
                          AND ISNULL(jh.IsDelete, 0) = 0
                    ) completed
                ) completed
                LEFT JOIN dbo.ServiceHead sh ON sh.Id = sch.ServiceHead
                LEFT JOIN dbo.ServiceType st ON st.Id = sch.ServiceType
                WHERE sale.SaleRow = 1
                  AND DATEADD(DAY, sch.DaysFrom, CAST(sale.InvoiceDate AS date)) >= @cutoverDate
                  AND NOT EXISTS
                  (
                      SELECT 1
                      FROM dbo.VehicleSaleBillHeader h
                      INNER JOIN dbo.VehicleSaleBillDetails d ON d.VehicleSaleBillId = h.Id
                      WHERE h.IsDeleted = 0
                        AND h.Status = N'Invoiced'
                        AND UPPER(LTRIM(RTRIM(d.ChassisNo))) = UPPER(LTRIM(RTRIM(sale.ChassisNo)))
                  )
                  AND NOT EXISTS
                  (
                      SELECT 1
                      FROM {Table} imported
                      WHERE UPPER(LTRIM(RTRIM(imported.ChassisNo))) = UPPER(LTRIM(RTRIM(sale.ChassisNo)))
                        AND imported.DealerCode = sale.DealerCode
                        AND imported.Sequence = sch.Seqno
                        AND imported.DueDate >= @cutoverDate
                        AND imported.Status <> N'Availed'
                  )
            ),
            LegacyReminders AS
            (
                SELECT
                    r.DealerCode,
                    COALESCE(r.DealerName, r.DealerCode) AS DealerName,
                    r.Zone,
                    r.State,
                    r.City,
                    r.ChassisNo,
                    r.InvoiceDate,
                    r.CustomerName,
                    r.MobileNo,
                    r.Email,
                    r.Address,
                    r.ServiceHead,
                    r.ServiceType,
                    r.Sequence,
                    r.DueDate,
                    r.ServiceDate,
                    N'Legacy carry-forward' AS Status,
                    r.ServicingDealer,
                    r.OdoReading,
                    CAST(NULL AS date) AS LastDmsServiceDate
                FROM {Table} r
                WHERE r.DueDate >= @cutoverDate
                  AND r.Status <> N'Availed'
                  AND (@chassisNo IS NULL OR r.ChassisNo = @chassisNo)
                  AND NOT EXISTS
                  (
                      SELECT 1
                      FROM dbo.VehicleSaleBillHeader h
                      INNER JOIN dbo.VehicleSaleBillDetails d ON d.VehicleSaleBillId = h.Id
                      WHERE h.IsDeleted = 0
                        AND UPPER(LTRIM(RTRIM(d.ChassisNo))) = UPPER(LTRIM(RTRIM(r.ChassisNo)))
                        AND h.DealerCode = r.DealerCode
                  )
                  AND NOT EXISTS
                  (
                      SELECT 1
                      FROM dbo.JobCardHeader newer
                      INNER JOIN dbo.JobCardCustomer newerCustomer ON newerCustomer.JobCardHeaderId = newer.Id
                      WHERE newer.JobinDate >= @cutoverDate
                        AND ISNULL(newer.IsDelete, 0) = 0
                        AND newer.Jobtype <> 1
                        AND newer.DealerCode = r.DealerCode
                        AND UPPER(LTRIM(RTRIM(newerCustomer.ChassisNo))) = UPPER(LTRIM(RTRIM(r.ChassisNo)))
                  )
                  {legacyDealerSql}
            ),
            AllReminders AS
            (
                SELECT DealerCode, DealerName, Zone, State, City, ChassisNo, InvoiceDate, CustomerName,
                       MobileNo, Email, Address, ServiceHead, ServiceType, Sequence, DueDate, ServiceDate,
                       Status, ServicingDealer, OdoReading, LastDmsServiceDate
                FROM DmsReminders
                UNION ALL
                SELECT DealerCode, DealerName, Zone, State, City, ChassisNo, InvoiceDate, CustomerName,
                       MobileNo, Email, Address, ServiceHead, ServiceType, Sequence, DueDate, ServiceDate,
                       Status, ServicingDealer, OdoReading, LastDmsServiceDate
                FROM LegacyDmsReminders
                UNION ALL
                SELECT DealerCode, DealerName, Zone, State, City, ChassisNo, InvoiceDate, CustomerName,
                       MobileNo, Email, Address, ServiceHead, ServiceType, Sequence, DueDate, ServiceDate,
                       Status, ServicingDealer, OdoReading, LastDmsServiceDate
                FROM LegacyReminders
            )
            """;
        var where = "WHERE DueDate >= @fromDate AND DueDate < @toDate";
        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);

        long total;
        await using (var count = new SqlCommand(
            $"{cte} SELECT COUNT_BIG(*) FROM AllReminders {where};", connection) { CommandTimeout = 120 })
        {
            AddDateParameters(count, query);
            count.Parameters.Add("@cutoverDate", SqlDbType.Date).Value = CutoverDate;
            AddNullableChassisParameter(count, query);
            count.Parameters.AddRange(Clone(dmsDealerParams));
            count.Parameters.AddRange(Clone(legacyDealerParams));
            count.Parameters.AddRange(Clone(legacyDmsDealerParams));
            total = Convert.ToInt64(await count.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture);
        }

        var rows = new List<ServiceReminderRow>();
        var offset = (query.Page - 1) * query.PageSize;
        var select = """
            SELECT DealerCode, DealerName, Zone, State, City, ChassisNo, InvoiceDate, CustomerName,
                   MobileNo, Email, Address, ServiceHead, ServiceType, Sequence, DueDate, ServiceDate,
                   Status, ServicingDealer, OdoReading, LastDmsServiceDate
            """;
        await using (var command = new SqlCommand(
            $"{cte} {select} FROM AllReminders {where} ORDER BY DueDate, DealerCode, ChassisNo " +
            "OFFSET @offset ROWS FETCH NEXT @pageSize ROWS ONLY;", connection))
        {
            AddDateParameters(command, query);
            command.Parameters.Add("@cutoverDate", SqlDbType.Date).Value = CutoverDate;
            AddNullableChassisParameter(command, query);
            command.Parameters.AddRange(Clone(dmsDealerParams));
            command.Parameters.AddRange(Clone(legacyDealerParams));
            command.Parameters.AddRange(Clone(legacyDmsDealerParams));
            command.Parameters.Add("@offset", SqlDbType.Int).Value = offset;
            command.Parameters.Add("@pageSize", SqlDbType.Int).Value = query.PageSize;
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
                rows.Add(ReadRow(reader));
        }

        return new ServiceReminderPage(total, query.Page, query.PageSize, rows);
    }

    public async Task<IReadOnlyList<ServiceReminderDealer>> GetDealersAsync(CancellationToken cancellationToken)
    {
        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);
        await using var command = new SqlCommand(
            $"""
            SELECT DealerCode, COALESCE(MAX(DealerName), DealerCode) AS DealerName
            FROM
            (
                SELECT Dealercode AS DealerCode, Compname AS DealerName
                FROM dbo.DealerMaster
                WHERE IsActive = 1
                UNION ALL
                SELECT DealerCode, DealerName
                FROM {Table}
            ) dealers
            GROUP BY DealerCode
            ORDER BY MAX(DealerName), DealerCode;
            """, connection);
        var rows = new List<ServiceReminderDealer>();
        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
            rows.Add(new ServiceReminderDealer(reader.GetString(0), reader.GetString(1)));
        return rows;
    }

    public async Task<ServiceReminderImportResult> ImportLegacyAsync(Stream workbook, CancellationToken cancellationToken)
    {
        using var excel = new LargeExcelWorkbook(workbook);
        var sheet = excel.Worksheets[0];
        var header = sheet.PeekRow(1);
        if (header.IsEmpty()) throw new ArgumentException("The first worksheet must have a header row.");
        var columns = ReadHeader(header);
        foreach (var required in new[] { "DealerCode", "ChassisNo", "Sequence", "DueDate", "Status" })
            if (!columns.ContainsKey(required))
                throw new ArgumentException($"The workbook is missing the required '{required}' column.");

        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);
        await AcquireImportLockAsync(connection, cancellationToken);
        await CreateStageAsync(connection, cancellationToken);

        var table = CreateImportTable();
        var duplicateCounts = new Dictionary<string, int>(StringComparer.Ordinal);
        var processed = 0;
        var affected = 0;
        var firstRow = true;
        foreach (var row in sheet.StreamRows())
        {
            cancellationToken.ThrowIfCancellationRequested();
            if (firstRow)
            {
                firstRow = false;
                continue;
            }

            var values = ParseRow(row, columns);
            var rowFingerprint = Fingerprint(values);
            duplicateCounts.TryGetValue(rowFingerprint, out var duplicateIndex);
            duplicateCounts[rowFingerprint] = duplicateIndex + 1;
            values[0] = Hash($"{rowFingerprint}:{duplicateIndex}");
            table.Rows.Add(values);
            processed++;

            if (table.Rows.Count >= BatchSize)
                affected += await WriteBatchAsync(connection, table, cancellationToken);
        }

        if (table.Rows.Count > 0)
            affected += await WriteBatchAsync(connection, table, cancellationToken);
        if (processed == 0) throw new ArgumentException("The workbook contains no reminder records.");
        return new ServiceReminderImportResult(processed, affected);
    }

    private static Dictionary<string, int> ReadHeader(LargeExcelRow row)
    {
        var aliases = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase)
        {
            ["DEALERNAME"] = "DealerName", ["DEALERCODE"] = "DealerCode", ["ZONE"] = "Zone",
            ["STATE"] = "State", ["CITY"] = "City", ["CHASISNO"] = "ChassisNo",
            ["CHASSISNO"] = "ChassisNo", ["INVOICEDATE"] = "InvoiceDate", ["PARTYNAME"] = "CustomerName",
            ["CUSTOMERNAME"] = "CustomerName", ["MOBILENO"] = "MobileNo", ["EMAIL"] = "Email",
            ["ADDRESS"] = "Address", ["SERVICEHEAD"] = "ServiceHead", ["SERVICETYPE"] = "ServiceType",
            ["SEQUENCE"] = "Sequence", ["DUEDATE"] = "DueDate", ["SERVICEDATE"] = "ServiceDate",
            ["STATUS"] = "Status", ["SERVDEALERSHIP"] = "ServicingDealer",
            ["SERVICINGDEALER"] = "ServicingDealer", ["ODOREADING"] = "OdoReading"
        };
        var result = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        var last = row.LastCellUsed()?.Address.ColumnNumber ?? 0;
        for (var index = 1; index <= last; index++)
        {
            var header = Normalize(row.Cell(index).Value.ToString(CultureInfo.InvariantCulture));
            if (aliases.TryGetValue(header, out var field))
                result[field] = index;
        }
        return result;
    }

    private static object?[] ParseRow(LargeExcelRow row, IReadOnlyDictionary<string, int> columns)
    {
        object? Value(string field, bool required = false)
        {
            if (!columns.TryGetValue(field, out var index)) return null;
            var cell = row.Cell(index).Value;
            if (cell.IsBlank) return null;
            if (cell.IsError) throw new ArgumentException($"Row {row.RowNumber()}: '{field}' contains an Excel error.");
            var text = cell.ToString(CultureInfo.InvariantCulture).Trim();
            if (text.Length == 0) return null;
            return text;
        }

        string? Text(string field, int maxLength, bool required = false)
        {
            var value = Value(field, required) as string;
            if (required && string.IsNullOrWhiteSpace(value))
                throw new ArgumentException($"Row {row.RowNumber()}: '{field}' is required.");
            if (value?.Length > maxLength)
                throw new ArgumentException($"Row {row.RowNumber()}: '{field}' exceeds {maxLength} characters.");
            return value;
        }

        DateTime? Date(string field)
        {
            if (!columns.TryGetValue(field, out var index)) return null;
            var value = row.Cell(index).Value;
            if (value.IsBlank) return null;
            if (value.IsDateTime) return value.GetDateTime().Date;
            if (value.IsNumber)
            {
                var serial = value.GetNumber();
                if (serial <= 0 || serial >= 2_958_466)
                    throw new ArgumentException($"Row {row.RowNumber()}: '{field}' is not a valid Excel date.");
                return DateTime.FromOADate(serial).Date;
            }
            var text = value.ToString(CultureInfo.InvariantCulture).Trim();
            string[] formats = ["d/M/yyyy", "dd/MM/yyyy", "d-MM-yyyy", "dd-MM-yyyy", "yyyy-MM-dd"];
            if (!DateTime.TryParseExact(text, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out var date))
                throw new ArgumentException($"Row {row.RowNumber()}: '{field}' value '{text}' is not a valid date.");
            return date.Date;
        }

        int? Integer(string field, bool required = false)
        {
            var value = Value(field) as string;
            if (value == null)
            {
                if (required) throw new ArgumentException($"Row {row.RowNumber()}: '{field}' is required.");
                return null;
            }
            if (!int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var result))
                throw new ArgumentException($"Row {row.RowNumber()}: '{field}' value '{value}' is not a whole number.");
            return result;
        }

        decimal? Decimal(string field)
        {
            var value = Value(field) as string;
            if (value == null) return null;
            if (!decimal.TryParse(value.Replace(",", ""), NumberStyles.Number, CultureInfo.InvariantCulture, out var result))
                throw new ArgumentException($"Row {row.RowNumber()}: '{field}' value '{value}' is not numeric.");
            return result;
        }

        var dueDate = Date("DueDate");
        if (dueDate == null) throw new ArgumentException($"Row {row.RowNumber()}: 'Due Date' is required.");
        var sequence = Integer("Sequence", required: true);
        var chassis = Text("ChassisNo", 50, required: true);
        var dealer = Text("DealerCode", 30, required: true);
        var status = Text("Status", 30, required: true);

        var values = new object?[Fields.Length + 1];
        values[1] = Text("DealerName", 200) ?? (object)DBNull.Value;
        values[2] = dealer!;
        values[3] = Text("Zone", 100) ?? (object)DBNull.Value;
        values[4] = Text("State", 100) ?? (object)DBNull.Value;
        values[5] = Text("City", 100) ?? (object)DBNull.Value;
        values[6] = chassis!;
        values[7] = Date("InvoiceDate") ?? (object)DBNull.Value;
        values[8] = Text("CustomerName", 200) ?? (object)DBNull.Value;
        values[9] = Text("MobileNo", 30) ?? (object)DBNull.Value;
        values[10] = Text("Email", 256) ?? (object)DBNull.Value;
        values[11] = Text("Address", 2000) ?? (object)DBNull.Value;
        values[12] = Text("ServiceHead", 100) ?? (object)DBNull.Value;
        values[13] = Text("ServiceType", 100) ?? (object)DBNull.Value;
        values[14] = sequence!.Value;
        values[15] = dueDate.Value;
        values[16] = Date("ServiceDate") ?? (object)DBNull.Value;
        values[17] = status!;
        values[18] = Text("ServicingDealer", 200) ?? (object)DBNull.Value;
        values[19] = Decimal("OdoReading") ?? (object)DBNull.Value;
        return values;
    }

    private static DataTable CreateImportTable()
    {
        var table = new DataTable();
        table.Columns.Add("SourceKey", typeof(string));
        table.Columns.Add("DealerName", typeof(string));
        table.Columns.Add("DealerCode", typeof(string));
        table.Columns.Add("Zone", typeof(string));
        table.Columns.Add("State", typeof(string));
        table.Columns.Add("City", typeof(string));
        table.Columns.Add("ChassisNo", typeof(string));
        table.Columns.Add("InvoiceDate", typeof(DateTime));
        table.Columns.Add("CustomerName", typeof(string));
        table.Columns.Add("MobileNo", typeof(string));
        table.Columns.Add("Email", typeof(string));
        table.Columns.Add("Address", typeof(string));
        table.Columns.Add("ServiceHead", typeof(string));
        table.Columns.Add("ServiceType", typeof(string));
        table.Columns.Add("Sequence", typeof(int));
        table.Columns.Add("DueDate", typeof(DateTime));
        table.Columns.Add("ServiceDate", typeof(DateTime));
        table.Columns.Add("Status", typeof(string));
        table.Columns.Add("ServicingDealer", typeof(string));
        table.Columns.Add("OdoReading", typeof(decimal));
        return table;
    }

    private static async Task CreateStageAsync(SqlConnection connection, CancellationToken cancellationToken)
    {
        const string sql = """
            IF OBJECT_ID('tempdb..#service_reminder_stage') IS NOT NULL DROP TABLE #service_reminder_stage;
            CREATE TABLE #service_reminder_stage
            (
                SourceKey char(64) NOT NULL,
                DealerName nvarchar(200) NULL, DealerCode nvarchar(30) NOT NULL, Zone nvarchar(100) NULL,
                State nvarchar(100) NULL, City nvarchar(100) NULL, ChassisNo nvarchar(50) NOT NULL,
                InvoiceDate date NULL, CustomerName nvarchar(200) NULL, MobileNo nvarchar(30) NULL,
                Email nvarchar(256) NULL, Address nvarchar(2000) NULL, ServiceHead nvarchar(100) NULL,
                ServiceType nvarchar(100) NULL, Sequence int NOT NULL, DueDate date NOT NULL,
                ServiceDate date NULL, Status nvarchar(30) NOT NULL, ServicingDealer nvarchar(200) NULL,
                OdoReading decimal(18,2) NULL
            );
            """;
        await using var command = new SqlCommand(sql, connection);
        await command.ExecuteNonQueryAsync(cancellationToken);
    }

    private static async Task<int> WriteBatchAsync(
        SqlConnection connection, DataTable table, CancellationToken cancellationToken)
    {
        await using (var truncate = new SqlCommand("TRUNCATE TABLE #service_reminder_stage;", connection))
            await truncate.ExecuteNonQueryAsync(cancellationToken);
        using (var bulk = new SqlBulkCopy(connection)
        {
            DestinationTableName = "#service_reminder_stage",
            BatchSize = table.Rows.Count,
            BulkCopyTimeout = 600
        })
        {
            foreach (DataColumn column in table.Columns)
                bulk.ColumnMappings.Add(column.ColumnName, column.ColumnName);
            await bulk.WriteToServerAsync(table, cancellationToken);
        }

        var assignments = string.Join(", ", Fields.Where(f => f != "DealerCode")
            .Select(f => $"target.[{f}] = source.[{f}]"));
        var columns = string.Join(", ", Fields.Select(f => $"[{f}]"));
        var sourceColumns = string.Join(", ", Fields.Select(f => $"source.[{f}]"));
        var sql = $"""
            MERGE {Table} AS target
            USING #service_reminder_stage AS source ON target.SourceKey = source.SourceKey
            WHEN MATCHED THEN UPDATE SET {assignments}, target.ImportedAt = SYSUTCDATETIME()
            WHEN NOT MATCHED BY TARGET THEN
                INSERT (SourceKey, {columns}, ImportedAt) VALUES (source.SourceKey, {sourceColumns}, SYSUTCDATETIME());
            SELECT @@ROWCOUNT;
            """;
        await using var command = new SqlCommand(sql, connection) { CommandTimeout = 120 };
        var affected = Convert.ToInt32(await command.ExecuteScalarAsync(cancellationToken), CultureInfo.InvariantCulture);
        table.Clear();
        return affected;
    }

    private static async Task AcquireImportLockAsync(SqlConnection connection, CancellationToken cancellationToken)
    {
        await using var command = new SqlCommand("sp_getapplock", connection)
        {
            CommandType = CommandType.StoredProcedure,
            CommandTimeout = 30
        };
        command.Parameters.AddWithValue("@Resource", "DMS_OldServiceReminderImport");
        command.Parameters.AddWithValue("@LockMode", "Exclusive");
        command.Parameters.AddWithValue("@LockOwner", "Session");
        command.Parameters.AddWithValue("@LockTimeout", 0);
        var returnValue = command.Parameters.Add("@return_value", SqlDbType.Int);
        returnValue.Direction = ParameterDirection.ReturnValue;
        await command.ExecuteNonQueryAsync(cancellationToken);
        if (Convert.ToInt32(returnValue.Value, CultureInfo.InvariantCulture) < 0)
            throw new InvalidOperationException("A legacy service reminder import is already running.");
    }

    private static string Fingerprint(object?[] row) =>
        Hash(string.Join('\u001f', row.Skip(1).Select(value => value switch
        {
            DBNull => "",
            DateTime date => date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
            IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
            _ => Convert.ToString(value, CultureInfo.InvariantCulture) ?? ""
        })));

    private static string Hash(string value) =>
        Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(value)));

    private static string Normalize(string value) =>
        new(value.Where(char.IsLetterOrDigit).Select(char.ToUpperInvariant).ToArray());

    private static (string Sql, SqlParameter[] Parameters) DealerFilter(
        string? dealerCode, string column, string parameterPrefix = "dealer")
    {
        if (string.IsNullOrWhiteSpace(dealerCode)) return ("", []);
        var codes = dealerCode.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        if (codes.Length == 0) return ("", []);
        var names = codes.Select((_, index) => $"@{parameterPrefix}{index}").ToArray();
        var parameters = codes.Select((code, index) =>
            new SqlParameter(names[index], SqlDbType.NVarChar, 30) { Value = code }).ToArray();
        return ($"AND {column} IN ({string.Join(", ", names)})", parameters);
    }

    private static SqlParameter[] Clone(IEnumerable<SqlParameter> parameters) =>
        parameters.Select(parameter => new SqlParameter(parameter.ParameterName, parameter.SqlDbType, parameter.Size)
        {
            Value = parameter.Value
        }).ToArray();

    private static void AddDateParameters(SqlCommand command, ServiceReminderQuery query)
    {
        command.Parameters.Add("@fromDate", SqlDbType.Date).Value = query.FromDate!.Value.Date;
        command.Parameters.Add("@toDate", SqlDbType.Date).Value = query.ToDate!.Value.Date.AddDays(1);
    }

    private static void AddChassisParameter(SqlCommand command, ServiceReminderQuery query)
    {
        if (!string.IsNullOrWhiteSpace(query.ChassisNo))
            command.Parameters.Add("@chassisNo", SqlDbType.NVarChar, 50).Value = query.ChassisNo.Trim();
    }

    private static void AddNullableChassisParameter(SqlCommand command, ServiceReminderQuery query)
    {
        command.Parameters.Add("@chassisNo", SqlDbType.NVarChar, 50).Value =
            string.IsNullOrWhiteSpace(query.ChassisNo) ? DBNull.Value : query.ChassisNo.Trim();
    }

    private static void ValidateQuery(ServiceReminderQuery query)
    {
        if (query.FromDate == null || query.ToDate == null)
            throw new ArgumentException("Choose a From Date and a To Date.");
        if (query.ToDate.Value.Date < query.FromDate.Value.Date)
            throw new ArgumentException("To Date cannot be before From Date.");
        if (query.ChassisNo is { Length: > 50 })
            throw new ArgumentException("Chassis number cannot exceed 50 characters.");
        if (query.Page < 1) throw new ArgumentException("Page must be greater than zero.");
        if (query.PageSize is < 1 or > 200) throw new ArgumentException("Page size must be between 1 and 200.");
    }

    private static ServiceReminderRow ReadRow(SqlDataReader reader)
    {
        string? Text(string name) => reader.IsDBNull(reader.GetOrdinal(name)) ? null : reader.GetString(reader.GetOrdinal(name));
        DateTime? Date(string name) => reader.IsDBNull(reader.GetOrdinal(name)) ? null : reader.GetDateTime(reader.GetOrdinal(name));
        int? Int(string name) => reader.IsDBNull(reader.GetOrdinal(name)) ? null : reader.GetInt32(reader.GetOrdinal(name));
        decimal? Decimal(string name) => reader.IsDBNull(reader.GetOrdinal(name)) ? null : reader.GetDecimal(reader.GetOrdinal(name));

        return new ServiceReminderRow(
            Text("DealerCode") ?? "",
            Text("DealerName") ?? "",
            Text("Zone"),
            Text("State"),
            Text("City"),
            Text("ChassisNo") ?? "",
            Date("InvoiceDate"),
            Text("CustomerName"),
            Text("MobileNo"),
            Text("Email"),
            Text("Address"),
            Text("ServiceHead"),
            Text("ServiceType"),
            Int("Sequence"),
            Date("DueDate"),
            Date("ServiceDate"),
            Text("Status"),
            Text("ServicingDealer"),
            Decimal("OdoReading"),
            Date("LastDmsServiceDate"));
    }
}
