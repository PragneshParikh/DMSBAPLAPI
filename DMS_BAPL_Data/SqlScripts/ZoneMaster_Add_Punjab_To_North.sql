SET NOCOUNT ON;
SET XACT_ABORT ON;

DECLARE @PunjabStateId INT;
DECLARE @PunjabStateCount INT;

SELECT
    @PunjabStateCount = COUNT(*),
    @PunjabStateId = MIN(state_id)
FROM dbo.states
WHERE UPPER(LTRIM(RTRIM(state_name))) = 'PUNJAB';

IF @PunjabStateCount <> 1
    THROW 51000, 'Expected exactly one Punjab row in dbo.states; no zone mapping was changed.', 1;

DECLARE @PunjabCityIds TABLE (city_id INT PRIMARY KEY);
INSERT INTO @PunjabCityIds (city_id)
SELECT city_id
FROM dbo.cities
WHERE state_id = @PunjabStateId;

DECLARE @PunjabDealerIds TABLE (dealer_id INT PRIMARY KEY);
INSERT INTO @PunjabDealerIds (dealer_id)
SELECT d.id
FROM dbo.DealerMaster d
WHERE TRY_CONVERT(INT, LTRIM(RTRIM(d.state))) = @PunjabStateId
   OR UPPER(LTRIM(RTRIM(d.state))) = 'PUNJAB'
   OR EXISTS
   (
       SELECT 1
       FROM dbo.cities c
       WHERE c.state_id = @PunjabStateId
         AND
         (
             TRY_CONVERT(INT, LTRIM(RTRIM(d.city))) = c.city_id
             OR UPPER(LTRIM(RTRIM(d.city))) = UPPER(LTRIM(RTRIM(c.city_name)))
         )
   );

BEGIN TRY
    BEGIN TRANSACTION;

    UPDATE z
    SET is_active = 0
    FROM dbo.zone_master z
    WHERE z.is_active = 1
      AND UPPER(LTRIM(RTRIM(ISNULL(z.zone, '')))) <> 'NORTH'
      AND
      (
          z.state_id = @PunjabStateId
          OR (z.state_id IS NULL AND z.city_id IN (SELECT city_id FROM @PunjabCityIds))
          OR z.dealer_id IN (SELECT dealer_id FROM @PunjabDealerIds)
      );

    IF NOT EXISTS
    (
        SELECT 1
        FROM dbo.zone_master
        WHERE state_id = @PunjabStateId
          AND dealer_id IS NULL
          AND city_id IS NULL
          AND is_active = 1
          AND UPPER(LTRIM(RTRIM(zone))) = 'NORTH'
    )
    BEGIN
        DECLARE @InactiveNorthRowId INT;
        SELECT TOP (1) @InactiveNorthRowId = id
        FROM dbo.zone_master
        WHERE state_id = @PunjabStateId
          AND dealer_id IS NULL
          AND city_id IS NULL
          AND is_active = 0
          AND UPPER(LTRIM(RTRIM(zone))) = 'NORTH'
        ORDER BY id;

        IF @InactiveNorthRowId IS NOT NULL
            UPDATE dbo.zone_master SET is_active = 1 WHERE id = @InactiveNorthRowId;
        ELSE
            INSERT INTO dbo.zone_master (zone, state_id, dealer_id, city_id, is_active)
            VALUES ('North', @PunjabStateId, NULL, NULL, 1);
    END;

    COMMIT TRANSACTION;
END TRY
BEGIN CATCH
    IF @@TRANCOUNT > 0 ROLLBACK TRANSACTION;
    THROW;
END CATCH;

SELECT 'Punjab mapped to North' AS Result, @PunjabStateId AS StateId;
SELECT d.dealercode, d.compname, d.city, d.state
FROM dbo.DealerMaster d
JOIN @PunjabDealerIds p ON p.dealer_id = d.id
ORDER BY d.compname;
