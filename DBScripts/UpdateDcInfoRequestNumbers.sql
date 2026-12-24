IF OBJECT_ID(N'dbo.DcInfoRequests', N'U') IS NULL
BEGIN
    ;THROW 50000, 'DcInfoRequests must exist before updating request numbers.', 1;
END;
GO

UPDATE dbo.DcInfoRequests
SET RequestNumber = CONCAT(N'DC/', DealerCode, N'/', YEAR(CreatedAt), N'/', Id)
WHERE RequestNumber <> CONCAT(N'DC/', DealerCode, N'/', YEAR(CreatedAt), N'/', Id);
GO
