IF COL_LENGTH('dbo.DealerMaster', 'erp_party_code') IS NULL
BEGIN
    ALTER TABLE dbo.DealerMaster
        ADD erp_party_code varchar(100) NULL;
END;
