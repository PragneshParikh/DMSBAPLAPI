using System.Data;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using DMS_BAPL_Data.Helpers;
using DMS_BAPL_Data.Services.JobCardServiceHistoryImportService;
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
        var chassisSql = string.IsNullOrWhiteSpace(query.ChassisNo) ? "" : "AND r.ChassisNo = @chassisNo";
        var saleChassisSql = string.IsNullOrWhiteSpace(query.ChassisNo) ? "" : "AND source.ChassisNo = @chassisNo";
        var status = query.Status?.Trim();
        var oldStatusSql = string.IsNullOrWhiteSpace(status) ? "" : "AND r.Status = @status";
        var sql = $"""
            DECLARE @minDays int;
            DECLARE @maxDays int;
            SELECT @minDays = MIN(DaysFrom), @maxDays = MAX(DaysFrom)
            FROM dbo.ModelwiseServiceSchedule
            WHERE Seqno IS NOT NULL;

            CREATE TABLE #Candidates
            (
                SourceType tinyint NOT NULL,
                SourceKey char(64) NULL,
                SourceId int NULL,
                ScheduleId int NULL,
                DealerCode nvarchar(100) NULL,
                ChassisNo nvarchar(100) NULL,
                Sequence int NOT NULL,
                DueDate date NOT NULL
            );

            INSERT INTO #Candidates
                (SourceType, SourceKey, SourceId, ScheduleId, DealerCode, ChassisNo, Sequence, DueDate)
            SELECT 0, r.SourceKey, NULL, NULL, r.DealerCode, r.ChassisNo, r.Sequence, r.DueDate
            FROM {Table} r
            WHERE r.DueDate >= @fromDate
              AND r.DueDate < @toDate
              AND r.DueDate < @cutoverDate
              {chassisSql}
              {oldStatusSql}
              {dealerSql};

            ;WITH LatestScheduleDates AS
            (
                SELECT OemmodelId, MAX(EffectiveDate) AS EffectiveDate
                FROM dbo.ModelwiseServiceSchedule
                GROUP BY OemmodelId
            ),
            LatestSchedules AS
            (
                SELECT sch.Id, sch.OemmodelId, sch.Seqno, sch.DaysFrom, sch.ServiceHead, sch.ServiceType,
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
            )
            INSERT INTO #Candidates
                (SourceType, SourceKey, SourceId, ScheduleId, DealerCode, ChassisNo, Sequence, DueDate)
            SELECT 1, NULL, sale.Id, sch.Id, sale.DealerCode, sale.ChassisNo, sch.Seqno,
                   CAST(DATEADD(DAY, sch.DaysFrom, CAST(sale.InvoiceDate AS date)) AS date)
            FROM
            (
                SELECT source.Id, source.DealerCode, source.ChassisNo, source.InvoiceDate, source.OEMModel,
                       ROW_NUMBER() OVER
                       (
                           PARTITION BY source.ChassisNo
                           ORDER BY source.InvoiceDate DESC, source.Id DESC
                       ) AS SaleRow
                FROM dbo.DMS_VehicleSales source
                WHERE source.ChassisNo IS NOT NULL
                  AND source.InvoiceDate IS NOT NULL
                  AND source.InvoiceDate >= DATEADD(DAY, -ISNULL(@maxDays, 0) - 1, @fromDate)
                  AND source.InvoiceDate < DATEADD(DAY, -ISNULL(@minDays, 0) + 1, @toDate)
                  AND source.InvoiceDate < @cutoverDate
                  {saleChassisSql}
                  {saleDealerSql}
            ) sale
            INNER JOIN dbo.OemmodelMaster om ON om.ModelName = sale.OEMModel
            INNER JOIN LatestSchedules sch ON sch.OemmodelId = om.Id AND sch.SequenceRow = 1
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
              );

            SELECT ROW_NUMBER() OVER
                   (ORDER BY page.DealerCode, page.ChassisNo, page.Sequence, page.DueDate) AS PageRow,
                   page.SourceType, page.SourceKey, page.SourceId, page.ScheduleId, page.DealerCode,
                   page.ChassisNo, page.Sequence, page.DueDate
            INTO #Page
            FROM
            (
                SELECT SourceType, SourceKey, SourceId, ScheduleId, DealerCode, ChassisNo, Sequence, DueDate
                FROM #Candidates
                ORDER BY DealerCode, ChassisNo, Sequence, DueDate
                OFFSET @offset ROWS FETCH NEXT @fetchSize ROWS ONLY
            ) page;

            SELECT CONVERT(bit, CASE WHEN EXISTS (SELECT 1 FROM #Page WHERE PageRow > @pageSize)
                                     THEN 1 ELSE 0 END) AS HasMore;

            SELECT p.DealerCode,
                   CASE WHEN p.SourceType = 1 THEN COALESCE(sale.DealerName, sale.DealerCode)
                        ELSE COALESCE(imported.DealerName, imported.DealerCode) END AS DealerName,
                   CAST(NULL AS nvarchar(100)) AS Zone,
                   CASE WHEN p.SourceType = 1 THEN sale.State ELSE imported.State END AS State,
                   CASE WHEN p.SourceType = 1 THEN sale.City ELSE imported.City END AS City,
                   p.ChassisNo,
                   CASE WHEN p.SourceType = 1 THEN sale.InvoiceDate ELSE imported.InvoiceDate END AS InvoiceDate,
                   CASE WHEN p.SourceType = 1 THEN sale.SoldTo ELSE imported.CustomerName END AS CustomerName,
                   CASE WHEN p.SourceType = 1 THEN sale.CusMob ELSE imported.MobileNo END AS MobileNo,
                   CASE WHEN p.SourceType = 1 THEN sale.PartyEmail ELSE imported.Email END AS Email,
                   CASE WHEN p.SourceType = 1 THEN COALESCE(NULLIF(sale.Address1, N''), sale.Address2)
                        ELSE imported.Address END AS Address,
                   CASE WHEN p.SourceType = 1 THEN serviceHead.ServiceHeadName ELSE imported.ServiceHead END AS ServiceHead,
                   CASE WHEN p.SourceType = 1 THEN serviceType.ServiceTypeName ELSE imported.ServiceType END AS ServiceType,
                   p.Sequence,
                   p.DueDate,
                   CASE WHEN p.SourceType = 1 AND completed.ServiceDate IS NOT NULL
                        THEN completed.ServiceDate ELSE imported.ServiceDate END AS ServiceDate,
                   CASE WHEN p.SourceType = 1 AND completed.ServiceDate IS NOT NULL
                        THEN N'Availed'
                        WHEN p.SourceType = 1 AND DATEADD(DAY, 15, DATEADD(DAY, schedule.DaysFrom, CAST(sale.InvoiceDate AS date)))
                             < CAST(GETDATE() AS date) THEN N'Lapsed'
                        WHEN p.SourceType = 1 THEN N'Upcoming'
                        ELSE imported.Status END AS Status,
                   CASE WHEN p.SourceType = 1
                        THEN COALESCE(completed.ServicingDealer, sale.DealerName)
                        ELSE imported.ServicingDealer END AS ServicingDealer,
                   CASE WHEN p.SourceType = 1 THEN completed.OdoReading ELSE imported.OdoReading END AS OdoReading,
                   CAST(NULL AS date) AS LastDmsServiceDate
            FROM #Page p
            LEFT JOIN {Table} imported ON p.SourceType = 0 AND imported.SourceKey = p.SourceKey
            LEFT JOIN dbo.DMS_VehicleSales sale ON p.SourceType = 1 AND sale.Id = p.SourceId
            LEFT JOIN dbo.ModelwiseServiceSchedule schedule ON schedule.Id = p.ScheduleId
            LEFT JOIN dbo.ServiceHead serviceHead ON serviceHead.Id = schedule.ServiceHead
            LEFT JOIN dbo.ServiceType serviceType ON serviceType.Id = schedule.ServiceType
            OUTER APPLY
            (
                SELECT TOP (1)
                    CAST(history.JobDate AS date) AS ServiceDate,
                    history.CompName AS ServicingDealer,
                    TRY_CONVERT(decimal(18, 2), history.KMS) AS OdoReading
                FROM dbo.DMS_ServiceHistory history
                WHERE p.SourceType = 1
                  AND history.ChassisNo = p.ChassisNo
                  AND history.JobType = serviceType.ServiceTypeName
                ORDER BY history.JobDate DESC, history.Id DESC
            ) completed
            WHERE p.PageRow <= @pageSize
            ORDER BY p.DealerCode, p.ChassisNo, p.Sequence, p.DueDate;
            """;
        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);

        var rows = new List<ServiceReminderRow>();
        var hasMore = false;
        var offset = (query.Page - 1) * query.PageSize;
        var fetchSize = query.PageSize + 1;
        await using (var command = new SqlCommand(sql, connection)
        {
            CommandTimeout = 120
        })
        {
            AddDateParameters(command, query);
            AddChassisParameter(command, query);
            if (!string.IsNullOrWhiteSpace(status))
                command.Parameters.Add("@status", SqlDbType.NVarChar, 30).Value = status;
            command.Parameters.Add("@cutoverDate", SqlDbType.Date).Value = CutoverDate;
            command.Parameters.AddRange(Clone(dealerParams));
            command.Parameters.AddRange(Clone(saleDealerParams));
            command.Parameters.Add("@offset", SqlDbType.Int).Value = offset;
            command.Parameters.Add("@fetchSize", SqlDbType.Int).Value = fetchSize;
            command.Parameters.Add("@pageSize", SqlDbType.Int).Value = query.PageSize;
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken))
                throw new InvalidOperationException("The legacy service reminder query did not return paging metadata.");
            hasMore = reader.GetBoolean(0);
            await reader.NextResultAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
                rows.Add(ReadRow(reader));
        }

        return new ServiceReminderPage(hasMore, query.Page, query.PageSize, rows);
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
        var status = query.Status?.Trim();
        if (string.IsNullOrEmpty(status))
        {
            status = null;
        }
        else
        {
            status = status.ToUpperInvariant() switch
            {
                "UPCOMING" => "Upcoming",
                "LAPSED" => "Lapsed",
                "AVAILED" => "Availed",
                "LEGACY CARRY-FORWARD" => "Legacy carry-forward",
                _ => throw new ArgumentException("Choose a valid service reminder status.")
            };
        }

        var (dmsDealerSql, dmsDealerParams) = DealerFilter(dealerCode, "h.DealerCode", "dmsDealer");
        var (legacyDealerSql, legacyDealerParams) = DealerFilter(dealerCode, "r.DealerCode", "legacyDealer");
        var (legacyDmsDealerSql, legacyDmsDealerParams) = DealerFilter(dealerCode, "source.DealerCode", "legacyDmsDealer");
        var dmsChassisSql = string.IsNullOrWhiteSpace(query.ChassisNo) ? "" : "AND c.ChassisNo = @chassisNo";
        var legacyDmsChassisSql = string.IsNullOrWhiteSpace(query.ChassisNo) ? "" : "AND source.ChassisNo = @chassisNo";
        var legacyChassisSql = string.IsNullOrWhiteSpace(query.ChassisNo) ? "" : "AND r.ChassisNo = @chassisNo";

        var generatedCandidatesSql = $"""
            INSERT INTO #BaseCandidates
                (SourceType, SourceId, HeaderId, DealerCode, ChassisNo, ServiceReminderChassisNo,
                 InvoiceDate, Sequence, DueDate, ServiceHeadId, ServiceTypeId)
            SELECT 1, c.Id, h.Id, h.DealerCode, c.ChassisNo,
                   UPPER(LTRIM(RTRIM(c.ChassisNo))), h.SaleDate, sch.Seqno,
                   CAST(DATEADD(DAY, sch.DaysFrom, CAST(h.SaleDate AS date)) AS date),
                   sch.ServiceHead, sch.ServiceType
            FROM dbo.VehicleSaleBillHeader h
            INNER JOIN dbo.VehicleSaleBillDetails c ON c.VehicleSaleBillId = h.Id
            OUTER APPLY
            (
                SELECT TOP (1) cd.ItemCode
                FROM dbo.ChassisDetails cd
                WHERE cd.ChassisNo = c.ChassisNo
                ORDER BY cd.Id DESC
            ) chassisItem
            CROSS APPLY
            (
                SELECT COALESCE(NULLIF(LTRIM(RTRIM(c.ItemCode)), ''),
                                NULLIF(LTRIM(RTRIM(chassisItem.ItemCode)), '')) AS EffectiveItemCode
            ) effectiveItem
            OUTER APPLY
            (
                SELECT TOP (1) im.Oemmodelname
                FROM dbo.ItemMaster im
                WHERE effectiveItem.EffectiveItemCode IS NOT NULL
                  AND im.Itemcode = effectiveItem.EffectiveItemCode
            ) itemByCode
            OUTER APPLY
            (
                SELECT TOP (1) im.Oemmodelname
                FROM dbo.ItemMaster im
                WHERE (effectiveItem.EffectiveItemCode IS NULL
                       OR itemByCode.Oemmodelname IS NULL)
                  AND im.Itemname = c.ModelName
            ) itemByName
            INNER JOIN dbo.OemmodelMaster om
                ON om.ModelName = COALESCE(itemByCode.Oemmodelname, itemByName.Oemmodelname)
            CROSS APPLY
            (
                SELECT sch.*
                FROM dbo.ModelwiseServiceSchedule sch
                WHERE sch.OemmodelId = om.Id
                  AND sch.Seqno IS NOT NULL
                  AND sch.DaysFrom IS NOT NULL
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
            WHERE h.IsDeleted = 0
              AND h.Status = 'Invoiced'
              AND c.ChassisNo IS NOT NULL
              {dmsChassisSql}
              AND h.SaleDate >= DATEADD(DAY, -ISNULL(@maxDays, 0) - 1, @fromDate)
              AND h.SaleDate < DATEADD(DAY, -ISNULL(@minDays, 0) + 1, @toDate)
              AND DATEADD(DAY, sch.DaysFrom, CAST(h.SaleDate AS date)) >= @fromDate
              AND DATEADD(DAY, sch.DaysFrom, CAST(h.SaleDate AS date)) < @toDate
              {dmsDealerSql};

            ;WITH CandidateSales AS
            (
                SELECT source.Id, source.DealerCode, source.ChassisNo, source.InvoiceDate, source.OEMModel,
                       UPPER(LTRIM(RTRIM(source.ChassisNo))) AS ServiceReminderChassisNo,
                       ROW_NUMBER() OVER
                       (
                           PARTITION BY UPPER(LTRIM(RTRIM(source.ChassisNo)))
                           ORDER BY source.InvoiceDate DESC, source.Id DESC
                       ) AS SaleRow
                FROM dbo.DMS_VehicleSales source
                WHERE source.ChassisNo IS NOT NULL
                  AND source.InvoiceDate IS NOT NULL
                  AND source.InvoiceDate >= DATEADD(DAY, -ISNULL(@maxDays, 0) - 1, @fromDate)
                  AND source.InvoiceDate < DATEADD(DAY, -ISNULL(@minDays, 0) + 1, @toDate)
                  {legacyDmsChassisSql}
                  {legacyDmsDealerSql}
            )
            INSERT INTO #BaseCandidates
                (SourceType, SourceId, HeaderId, DealerCode, ChassisNo, ServiceReminderChassisNo,
                 InvoiceDate, Sequence, DueDate, ServiceHeadId, ServiceTypeId)
            SELECT CASE WHEN DATEADD(DAY, sch.DaysFrom, CAST(sale.InvoiceDate AS date)) >= @cutoverDate
                        THEN 2 ELSE 4 END,
                   sale.Id, NULL, sale.DealerCode, sale.ChassisNo,
                   sale.ServiceReminderChassisNo, sale.InvoiceDate, sch.Seqno,
                   CAST(DATEADD(DAY, sch.DaysFrom, CAST(sale.InvoiceDate AS date)) AS date),
                   sch.ServiceHead, sch.ServiceType
            FROM CandidateSales sale
            INNER JOIN dbo.OemmodelMaster om ON om.ModelName = sale.OEMModel
            CROSS APPLY
            (
                SELECT sch.*
                FROM dbo.ModelwiseServiceSchedule sch
                WHERE sch.OemmodelId = om.Id
                  AND sch.Seqno IS NOT NULL
                  AND sch.DaysFrom IS NOT NULL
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
            WHERE sale.SaleRow = 1
              AND DATEADD(DAY, sch.DaysFrom, CAST(sale.InvoiceDate AS date)) >= @fromDate
              AND DATEADD(DAY, sch.DaysFrom, CAST(sale.InvoiceDate AS date)) < @toDate
              AND
              (
                  (
                      DATEADD(DAY, sch.DaysFrom, CAST(sale.InvoiceDate AS date)) >= @cutoverDate
                      AND NOT EXISTS
                      (
                          SELECT 1
                          FROM dbo.VehicleSaleBillHeader h
                          INNER JOIN dbo.VehicleSaleBillDetails d ON d.VehicleSaleBillId = h.Id
                          WHERE h.IsDeleted = 0
                            AND h.Status = 'Invoiced'
                            AND d.ServiceReminderChassisNo = sale.ServiceReminderChassisNo
                      )
                      AND NOT EXISTS
                      (
                          SELECT 1
                          FROM {Table} imported
                          WHERE imported.ServiceReminderChassisNo = sale.ServiceReminderChassisNo
                            AND imported.DealerCode = sale.DealerCode
                            AND imported.Sequence = sch.Seqno
                            AND imported.DueDate >= @cutoverDate
                            AND imported.Status <> N'Availed'
                      )
                  )
                  OR
                  (
                      DATEADD(DAY, sch.DaysFrom, CAST(sale.InvoiceDate AS date)) < @cutoverDate
                      AND sale.InvoiceDate < @cutoverDate
                      AND NOT EXISTS
                      (
                          SELECT 1
                          FROM {Table} imported
                          WHERE imported.ServiceReminderChassisNo = sale.ServiceReminderChassisNo
                            AND imported.Sequence = sch.Seqno
                      )
                  )
              );
            """;

        var oldDmsCandidateSql = status is null or "Legacy carry-forward" ? """
            INSERT INTO #Candidates
                (SourceType, SourceKey, SourceId, HeaderId, DealerCode, ChassisNo,
                 ServiceReminderChassisNo, InvoiceDate, Sequence, DueDate, Status,
                 ServiceDate, LastDmsServiceDate, OdoReading, ServiceHeadId, ServiceTypeId)
            SELECT 4, NULL, b.SourceId, NULL, b.DealerCode, b.ChassisNo,
                   b.ServiceReminderChassisNo, b.InvoiceDate, b.Sequence, b.DueDate,
                   N'Upcoming', NULL, NULL, NULL, b.ServiceHeadId, b.ServiceTypeId
            FROM #BaseCandidates b
            WHERE b.SourceType = 4;
            """ : """
            INSERT INTO #Candidates
                (SourceType, SourceKey, SourceId, HeaderId, DealerCode, ChassisNo,
                 ServiceReminderChassisNo, InvoiceDate, Sequence, DueDate, Status,
                 ServiceDate, LastDmsServiceDate, OdoReading, ServiceHeadId, ServiceTypeId)
            SELECT 4, NULL, b.SourceId, NULL, b.DealerCode, b.ChassisNo,
                   b.ServiceReminderChassisNo, b.InvoiceDate, b.Sequence, b.DueDate,
                   CASE WHEN completed.ServiceDate IS NOT NULL THEN N'Availed'
                        WHEN DATEADD(DAY, 15, b.DueDate) < CAST(GETDATE() AS date) THEN N'Lapsed'
                        ELSE N'Upcoming' END,
                   completed.ServiceDate, NULL, completed.OdoReading,
                   b.ServiceHeadId, b.ServiceTypeId
            FROM #BaseCandidates b
            LEFT JOIN dbo.ServiceType serviceType ON serviceType.Id = b.ServiceTypeId
            OUTER APPLY
            (
                SELECT TOP (1)
                    CAST(history.JobDate AS date) AS ServiceDate,
                    TRY_CONVERT(decimal(18, 2), history.KMS) AS OdoReading
                FROM dbo.DMS_ServiceHistory history
                WHERE history.ChassisNo = b.ChassisNo
                  AND history.JobType = serviceType.ServiceTypeName
                ORDER BY history.JobDate DESC, history.Id DESC
            ) completed
            WHERE b.SourceType = 4;
            """;

        // Legacy-only queries still materialize current keys so they suppress duplicate archive rows.
        var progressSql = status == "Legacy carry-forward" ? """
            INSERT INTO #Candidates
                (SourceType, SourceKey, SourceId, HeaderId, DealerCode, ChassisNo,
                 ServiceReminderChassisNo, InvoiceDate, Sequence, DueDate, Status,
                 ServiceDate, LastDmsServiceDate, OdoReading, ServiceHeadId, ServiceTypeId)
            SELECT b.SourceType, NULL, b.SourceId, b.HeaderId, b.DealerCode, b.ChassisNo,
                   b.ServiceReminderChassisNo, b.InvoiceDate, b.Sequence, b.DueDate,
                   N'Upcoming', NULL, NULL, NULL, b.ServiceHeadId, b.ServiceTypeId
            FROM #BaseCandidates b;
            """ : $"""
            SELECT DISTINCT DealerCode, ServiceReminderChassisNo
            INTO #CandidateKeys
            FROM #BaseCandidates
            WHERE SourceType IN (1, 2);
            CREATE UNIQUE CLUSTERED INDEX IX_CandidateKeys ON #CandidateKeys (DealerCode, ServiceReminderChassisNo);

            SELECT chassis.ServiceReminderChassisNo,
                   COUNT(jh.Id) AS DmsCompletedCount,
                   CAST(MAX(jh.JobinDate) AS date) AS LastJobDate,
                   MAX(jh.Vehiclekms) AS MaxVehicleKms
            INTO #DmsProgress
            FROM (SELECT DISTINCT ServiceReminderChassisNo FROM #CandidateKeys) chassis
            LEFT JOIN dbo.JobCardCustomer jc
                ON jc.ServiceReminderChassisNo = chassis.ServiceReminderChassisNo
            LEFT JOIN dbo.JobCardHeader jh
                ON jh.Id = jc.JobCardHeaderId
               AND jh.Jobtype <> 1
               AND ISNULL(jh.IsDelete, 0) = 0
            GROUP BY chassis.ServiceReminderChassisNo;

            SELECT keys.DealerCode,
                   keys.ServiceReminderChassisNo,
                   CASE WHEN COALESCE(legacy.LegacyCompletedCount, 0) > COALESCE(dms.DmsCompletedCount, 0)
                        THEN COALESCE(legacy.LegacyCompletedCount, 0)
                        ELSE COALESCE(dms.DmsCompletedCount, 0) END AS CompletedCount,
                   dms.LastJobDate,
                   dms.MaxVehicleKms
            INTO #Progress
            FROM #CandidateKeys keys
            LEFT JOIN #DmsProgress dms
                ON dms.ServiceReminderChassisNo = keys.ServiceReminderChassisNo
            OUTER APPLY
            (
                SELECT MAX(r.Sequence) AS LegacyCompletedCount
                FROM dbo.DMS_OldServiceReminder r
                WHERE r.ServiceReminderChassisNo = keys.ServiceReminderChassisNo
                  AND r.DealerCode = keys.DealerCode
                  AND r.Status = N'Availed'
                  AND r.ServiceDate IS NOT NULL
            ) legacy;

            INSERT INTO #Candidates
                (SourceType, SourceKey, SourceId, HeaderId, DealerCode, ChassisNo,
                 ServiceReminderChassisNo, InvoiceDate, Sequence, DueDate, Status,
                 ServiceDate, LastDmsServiceDate, OdoReading, ServiceHeadId, ServiceTypeId)
            SELECT b.SourceType, NULL, b.SourceId, b.HeaderId, b.DealerCode, b.ChassisNo,
                   b.ServiceReminderChassisNo, b.InvoiceDate, b.Sequence, b.DueDate,
                   CASE WHEN b.Sequence <= p.CompletedCount THEN N'Availed'
                        WHEN b.DueDate < CAST(GETDATE() AS date) THEN N'Lapsed'
                        ELSE N'Upcoming' END,
                   CASE WHEN b.Sequence <= p.CompletedCount THEN p.LastJobDate ELSE NULL END,
                   p.LastJobDate,
                   CAST(p.MaxVehicleKms AS decimal(18, 2)),
                   b.ServiceHeadId, b.ServiceTypeId
            FROM #BaseCandidates b
            INNER JOIN #Progress p
                ON p.ServiceReminderChassisNo = b.ServiceReminderChassisNo
               AND (p.DealerCode = b.DealerCode OR (p.DealerCode IS NULL AND b.DealerCode IS NULL))
            WHERE b.SourceType IN (1, 2);
            {oldDmsCandidateSql}
            """;

        var legacyCandidatesSql = status is null or "Legacy carry-forward" ? $"""
            INSERT INTO #Candidates
                (SourceType, SourceKey, SourceId, HeaderId, DealerCode, ChassisNo,
                 ServiceReminderChassisNo, InvoiceDate, Sequence, DueDate, Status,
                 ServiceDate, LastDmsServiceDate, OdoReading, ServiceHeadId, ServiceTypeId)
            SELECT 3, r.SourceKey, NULL, NULL, r.DealerCode, r.ChassisNo,
                   r.ServiceReminderChassisNo, r.InvoiceDate, r.Sequence, r.DueDate,
                   N'Legacy carry-forward', r.ServiceDate, NULL, r.OdoReading, NULL, NULL
            FROM {Table} r
            WHERE r.DueDate >= @cutoverDate
              AND r.DueDate >= @fromDate
              AND r.DueDate < @toDate
              AND r.Status <> N'Availed'
              {legacyChassisSql}
              {legacyDealerSql}
              AND NOT EXISTS
              (
                  SELECT 1
                  FROM dbo.VehicleSaleBillHeader h
                  INNER JOIN dbo.VehicleSaleBillDetails d ON d.VehicleSaleBillId = h.Id
                  WHERE h.IsDeleted = 0
                    AND d.ServiceReminderChassisNo = r.ServiceReminderChassisNo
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
                    AND newerCustomer.ServiceReminderChassisNo = r.ServiceReminderChassisNo
              );
            """ : "";

        var oldImportedCandidatesSql = $"""
            INSERT INTO #Candidates
                (SourceType, SourceKey, SourceId, HeaderId, DealerCode, ChassisNo,
                 ServiceReminderChassisNo, InvoiceDate, Sequence, DueDate, Status,
                 ServiceDate, LastDmsServiceDate, OdoReading, ServiceHeadId, ServiceTypeId)
            SELECT 5, r.SourceKey, NULL, NULL, r.DealerCode, r.ChassisNo,
                   r.ServiceReminderChassisNo, r.InvoiceDate, r.Sequence, r.DueDate, r.Status,
                   r.ServiceDate, NULL, r.OdoReading, NULL, NULL
            FROM {Table} r
            WHERE r.DueDate >= @fromDate
              AND r.DueDate < @toDate
              AND r.DueDate < @cutoverDate
              {legacyChassisSql}
              {legacyDealerSql};
            """;

        var sql = $"""
            DECLARE @minDays int;
            DECLARE @maxDays int;
            SELECT @minDays = MIN(DaysFrom), @maxDays = MAX(DaysFrom)
            FROM dbo.ModelwiseServiceSchedule
            WHERE Seqno IS NOT NULL;

            CREATE TABLE #BaseCandidates
            (
                SourceType tinyint NOT NULL,
                SourceId int NOT NULL,
                HeaderId int NULL,
                DealerCode nvarchar(100) NULL,
                ChassisNo nvarchar(100) NOT NULL,
                ServiceReminderChassisNo nvarchar(100) NOT NULL,
                InvoiceDate datetime NULL,
                Sequence int NOT NULL,
                DueDate date NOT NULL,
                ServiceHeadId int NULL,
                ServiceTypeId int NULL
            );
            CREATE TABLE #Candidates
            (
                SourceType tinyint NOT NULL,
                SourceKey char(64) NULL,
                SourceId int NULL,
                HeaderId int NULL,
                DealerCode nvarchar(100) NULL,
                ChassisNo nvarchar(100) NOT NULL,
                ServiceReminderChassisNo nvarchar(100) NOT NULL,
                InvoiceDate datetime NULL,
                Sequence int NOT NULL,
                DueDate date NOT NULL,
                Status nvarchar(30) NOT NULL,
                ServiceDate date NULL,
                LastDmsServiceDate date NULL,
                OdoReading decimal(18, 2) NULL,
                ServiceHeadId int NULL,
                ServiceTypeId int NULL
            );

            {generatedCandidatesSql}
            {progressSql}
            {legacyCandidatesSql}
            {oldImportedCandidatesSql}

            ;WITH RankedCandidates AS
            (
                SELECT c.*,
                       ROW_NUMBER() OVER
                       (
                           PARTITION BY c.ServiceReminderChassisNo, c.Sequence, c.DueDate
                           ORDER BY CASE c.SourceType
                                        WHEN 1 THEN 1
                                        WHEN 2 THEN 2
                                        WHEN 3 THEN 3
                                        WHEN 4 THEN 4
                                        ELSE 5
                                    END,
                                    c.DealerCode, c.SourceId, c.SourceKey
                       ) AS DuplicateRow
                FROM #Candidates c
            )
            SELECT SourceType, SourceKey, SourceId, HeaderId, DealerCode, ChassisNo,
                   ServiceReminderChassisNo, InvoiceDate, Sequence, DueDate, Status,
                   ServiceDate, LastDmsServiceDate, OdoReading, ServiceHeadId, ServiceTypeId
            INTO #UniqueCandidates
            FROM RankedCandidates
            WHERE DuplicateRow = 1
              AND (@status IS NULL OR Status = @status);

            CREATE NONCLUSTERED INDEX IX_UniqueCandidates_Page
                ON #UniqueCandidates (DueDate, DealerCode, ChassisNo, Sequence, SourceType);

            SELECT ROW_NUMBER() OVER
                   (ORDER BY page.DueDate, page.DealerCode, page.ChassisNo, page.Sequence, page.SourceType,
                             page.SourceId, page.SourceKey) AS PageRow,
                   page.*
            INTO #Page
            FROM
            (
                SELECT *
                FROM #UniqueCandidates
                ORDER BY DueDate, DealerCode, ChassisNo, Sequence, SourceType, SourceId, SourceKey
                OFFSET @offset ROWS FETCH NEXT @fetchSize ROWS ONLY
            ) page;

            SELECT CONVERT(bit, CASE WHEN EXISTS (SELECT 1 FROM #Page WHERE PageRow > @pageSize)
                                     THEN 1 ELSE 0 END) AS HasMore;

            SELECT p.DealerCode,
                   CASE p.SourceType
                       WHEN 1 THEN COALESCE(dealer.Compname, h.DealerCode)
                       WHEN 2 THEN COALESCE(sale.DealerName, sale.DealerCode)
                       WHEN 4 THEN COALESCE(sale.DealerName, sale.DealerCode)
                       ELSE COALESCE(legacy.DealerName, legacy.DealerCode)
                   END AS DealerName,
                   zone.Zone,
                   CASE p.SourceType WHEN 1 THEN dealer.State WHEN 2 THEN sale.State
                        WHEN 4 THEN sale.State ELSE legacy.State END AS State,
                   CASE p.SourceType WHEN 1 THEN dealer.City WHEN 2 THEN sale.City
                        WHEN 4 THEN sale.City ELSE legacy.City END AS City,
                   p.ChassisNo,
                   CASE p.SourceType WHEN 1 THEN h.SaleDate WHEN 2 THEN sale.InvoiceDate
                        WHEN 4 THEN sale.InvoiceDate ELSE legacy.InvoiceDate END AS InvoiceDate,
                   CASE p.SourceType
                       WHEN 1 THEN COALESCE(latestCustomer.CustomerName, h.CustomerName, ledger.LedgerName)
                       WHEN 2 THEN sale.SoldTo
                       WHEN 4 THEN sale.SoldTo
                       ELSE legacy.CustomerName
                   END AS CustomerName,
                   CASE p.SourceType
                       WHEN 1 THEN COALESCE(latestCustomer.CustomerMobile, ledger.MobileNumber)
                       WHEN 2 THEN sale.CusMob
                       WHEN 4 THEN sale.CusMob
                       ELSE legacy.MobileNo
                   END AS MobileNo,
                   CASE p.SourceType
                       WHEN 1 THEN COALESCE(latestCustomer.Email, ledger.EMail)
                       WHEN 2 THEN sale.PartyEmail
                       WHEN 4 THEN sale.PartyEmail
                       ELSE legacy.Email
                   END AS Email,
                   CASE p.SourceType
                       WHEN 1 THEN COALESCE(latestCustomer.Address1, ledger.Address)
                       WHEN 2 THEN COALESCE(NULLIF(sale.Address1, N''), sale.Address2)
                       WHEN 4 THEN COALESCE(NULLIF(sale.Address1, N''), sale.Address2)
                       ELSE legacy.Address
                   END AS Address,
                   CASE WHEN p.SourceType IN (3, 5) THEN legacy.ServiceHead ELSE serviceHead.ServiceHeadName END AS ServiceHead,
                   CASE WHEN p.SourceType IN (3, 5) THEN legacy.ServiceType ELSE serviceType.ServiceTypeName END AS ServiceType,
                   p.Sequence,
                   p.DueDate,
                   CASE WHEN p.SourceType = 4 THEN oldDmsHistory.ServiceDate ELSE p.ServiceDate END AS ServiceDate,
                   CASE WHEN p.SourceType = 4 AND oldDmsHistory.ServiceDate IS NOT NULL THEN N'Availed'
                        WHEN p.SourceType = 4 AND DATEADD(DAY, 15, p.DueDate) < CAST(GETDATE() AS date) THEN N'Lapsed'
                        WHEN p.SourceType = 4 THEN N'Upcoming'
                        ELSE p.Status END AS Status,
                   CASE WHEN p.SourceType = 4 THEN COALESCE(oldDmsHistory.ServicingDealer, sale.DealerName)
                        WHEN p.SourceType = 5 THEN legacy.ServicingDealer
                        WHEN p.Status = N'Availed' THEN jobCardService.ServicingDealer
                        ELSE NULL END AS ServicingDealer,
                   CASE WHEN p.SourceType = 4 THEN oldDmsHistory.OdoReading
                        WHEN p.SourceType = 5 THEN legacy.OdoReading
                        WHEN p.Status = N'Availed' THEN COALESCE(jobCardService.OdoReading, p.OdoReading)
                        ELSE NULL END AS OdoReading,
                   CASE WHEN p.LastDmsServiceDate IS NULL
                              OR latestDmsHistory.ServiceDate > p.LastDmsServiceDate
                        THEN latestDmsHistory.ServiceDate
                        ELSE p.LastDmsServiceDate END AS LastDmsServiceDate
            FROM #Page p
            LEFT JOIN {Table} legacy ON p.SourceType IN (3, 5) AND legacy.SourceKey = p.SourceKey
            LEFT JOIN dbo.VehicleSaleBillHeader h ON p.SourceType = 1 AND h.Id = p.HeaderId
            LEFT JOIN dbo.DMS_VehicleSales sale ON p.SourceType IN (2, 4) AND sale.Id = p.SourceId
            LEFT JOIN dbo.DealerMaster dealer ON dealer.Dealercode = p.DealerCode
            LEFT JOIN dbo.LedgerMaster ledger ON p.SourceType = 1 AND ledger.Id = h.LedgerId
            LEFT JOIN dbo.ServiceHead serviceHead ON serviceHead.Id = p.ServiceHeadId
            LEFT JOIN dbo.ServiceType serviceType ON serviceType.Id = p.ServiceTypeId
            OUTER APPLY
            (
                SELECT TOP (1)
                    CAST(history.JobDate AS date) AS ServiceDate,
                    history.CompName AS ServicingDealer,
                    TRY_CONVERT(decimal(18, 2), history.KMS) AS OdoReading
                FROM dbo.DMS_ServiceHistory history
                WHERE p.SourceType = 4
                  AND history.ChassisNo = p.ChassisNo
                  AND history.JobType = serviceType.ServiceTypeName
                ORDER BY history.JobDate DESC, history.Id DESC
            ) oldDmsHistory
            OUTER APPLY
            (
                SELECT TOP (1) CAST(history.JobDate AS date) AS ServiceDate
                FROM dbo.DMS_ServiceHistory history
                WHERE history.ChassisNo = p.ChassisNo
                  AND history.JobDate IS NOT NULL
                ORDER BY history.JobDate DESC, history.Id DESC
            ) latestDmsHistory
            OUTER APPLY
            (
                SELECT TOP (1) zm.Zone
                FROM dbo.zone_master zm
                WHERE zm.dealer_id = dealer.Id
                  AND zm.is_active = 1
                ORDER BY zm.Id
            ) zone
            OUTER APPLY
            (
                SELECT TOP (1)
                    jc.CustomerName, jc.CustomerMobile, jc.Email, jc.Address1
                FROM dbo.JobCardHeader jh
                INNER JOIN dbo.JobCardCustomer jc ON jc.JobCardHeaderId = jh.Id
                WHERE p.SourceType = 1
                  AND jc.ServiceReminderChassisNo = p.ServiceReminderChassisNo
                  AND ISNULL(jh.IsDelete, 0) = 0
                ORDER BY jh.JobinDate DESC, jh.Id DESC
            ) latestCustomer
            OUTER APPLY
            (
                SELECT TOP (1)
                    dm.Compname AS ServicingDealer,
                    CAST(jh.Vehiclekms AS decimal(18, 2)) AS OdoReading
                FROM dbo.JobCardHeader jh
                INNER JOIN dbo.JobCardCustomer jc ON jc.JobCardHeaderId = jh.Id
                LEFT JOIN dbo.DealerMaster dm ON dm.Dealercode = jh.DealerCode
                WHERE p.Status = N'Availed'
                  AND jc.ServiceReminderChassisNo = p.ServiceReminderChassisNo
                  AND ISNULL(jh.IsDelete, 0) = 0
                  AND jh.Jobtype <> 1
                ORDER BY jh.JobinDate DESC, jh.Id DESC
            ) jobCardService
            WHERE p.PageRow <= @pageSize
            ORDER BY p.DueDate, p.DealerCode, p.ChassisNo, p.Sequence, p.SourceType, p.SourceId, p.SourceKey;
            """;

        await using var connection = CreateConnection();
        await connection.OpenAsync(cancellationToken);
        var rows = new List<ServiceReminderRow>();
        var offset = (query.Page - 1) * query.PageSize;
        var fetchSize = query.PageSize + 1;
        var hasMore = false;

        await using (var command = new SqlCommand(sql, connection) { CommandTimeout = 120 })
        {
            AddDateParameters(command, query);
            AddNullableChassisParameter(command, query);
            command.Parameters.Add("@cutoverDate", SqlDbType.Date).Value = CutoverDate;
            command.Parameters.Add("@status", SqlDbType.NVarChar, 30).Value = status is null ? DBNull.Value : status;
            command.Parameters.AddRange(Clone(dmsDealerParams));
            command.Parameters.AddRange(Clone(legacyDealerParams));
            command.Parameters.AddRange(Clone(legacyDmsDealerParams));
            command.Parameters.Add("@offset", SqlDbType.Int).Value = offset;
            command.Parameters.Add("@fetchSize", SqlDbType.Int).Value = fetchSize;
            command.Parameters.Add("@pageSize", SqlDbType.Int).Value = query.PageSize;

            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            if (!await reader.ReadAsync(cancellationToken))
                throw new InvalidOperationException("The service reminder query did not return paging metadata.");
            hasMore = reader.GetBoolean(0);
            await reader.NextResultAsync(cancellationToken);
            while (await reader.ReadAsync(cancellationToken))
                rows.Add(ReadRow(reader));
        }

        await EnrichFromServiceHistoryAsync(rows, cancellationToken);
        return new ServiceReminderPage(hasMore, query.Page, query.PageSize, rows);
    }
    private async Task EnrichFromServiceHistoryAsync(
        List<ServiceReminderRow> rows, CancellationToken cancellationToken)
    {
        var requests = rows
            .Select((row, index) => new { row, index })
            .Where(item =>
                string.Equals(item.row.Status, "Availed", StringComparison.OrdinalIgnoreCase) &&
                !string.IsNullOrWhiteSpace(item.row.ChassisNo) &&
                !string.IsNullOrWhiteSpace(item.row.ServiceType))
            .ToArray();
        if (requests.Length == 0) return;

        var values = string.Join(", ", requests.Select((_, index) =>
            $"({requests[index].index}, @chassis{index}, @serviceType{index})"));
        var connectionString = JcshTarget.ConnectionString(_configuration);
        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException("The service history database connection is not configured.");

        await using var connection = new SqlConnection(connectionString);
        await connection.OpenAsync(cancellationToken);
        await using var command = new SqlCommand(
            $"""
            SELECT requested.RowIndex,
                   CAST(history.JobDate AS date) AS ServiceDate,
                   history.CompName AS ServicingDealer,
                   TRY_CONVERT(decimal(18, 2), history.KMS) AS OdoReading
            FROM (VALUES {values}) requested(RowIndex, ChassisNo, ServiceType)
            OUTER APPLY
            (
                SELECT TOP (1) history.JobDate, history.CompName, history.KMS
                FROM dbo.DMS_ServiceHistory history
                WHERE history.ChassisNo = requested.ChassisNo
                  AND history.JobType = requested.ServiceType
                ORDER BY history.JobDate DESC, history.Id DESC
            ) history;
            """, connection)
        {
            CommandTimeout = 60
        };

        for (var index = 0; index < requests.Length; index++)
        {
            var chassisNo = requests[index].row.ChassisNo;
            var serviceType = requests[index].row.ServiceType!;
            command.Parameters.Add($"@chassis{index}", SqlDbType.NVarChar, StringParameterSize(chassisNo)).Value = chassisNo;
            command.Parameters.Add($"@serviceType{index}", SqlDbType.NVarChar, StringParameterSize(serviceType)).Value = serviceType;
        }

        await using var reader = await command.ExecuteReaderAsync(cancellationToken);
        while (await reader.ReadAsync(cancellationToken))
        {
            var rowIndex = reader.GetInt32(0);
            var current = rows[rowIndex];
            var serviceDate = reader.IsDBNull(1) ? (DateTime?)null : reader.GetDateTime(1);

            rows[rowIndex] = current with
            {
                ServiceDate = serviceDate ?? current.ServiceDate,
                LastDmsServiceDate = serviceDate ?? current.LastDmsServiceDate,
                ServicingDealer = reader.IsDBNull(2) || string.IsNullOrWhiteSpace(reader.GetString(2))
                    ? current.ServicingDealer
                    : reader.GetString(2),
                OdoReading = reader.IsDBNull(3) ? current.OdoReading : reader.GetDecimal(3)
            };
        }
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

    private static int StringParameterSize(string value) =>
        value.Length > 4000 ? -1 : Math.Max(1, value.Length);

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
