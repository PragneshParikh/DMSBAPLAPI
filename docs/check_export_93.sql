-- 29.12.2026 Why is Excel (Export) not shown on Parts Stock Details (page 93) for a dealer login?
-- Set the dealer code you log in with:
DECLARE @Dealer varchar(20) = 'CUS0288';

-- 1) roles of that dealer's login(s) and their rights on page 93 (Permission: 1 View, 32 Export, 16 Print)
SELECT u.UserName, r.Name AS RoleName, w.SubMenuId, w.Permission,
       CASE WHEN w.Permission & 1 = 1 THEN 'Y' ELSE 'N' END AS HasView,
       CASE WHEN w.Permission & 32 = 32 THEN 'Y' ELSE 'N' END AS HasExport
FROM dbo.AspNetUsers u
JOIN dbo.AspNetUserRoles ur ON ur.UserId = u.Id
JOIN dbo.AspNetRoles r ON r.Id = ur.RoleId
LEFT JOIN dbo.RoleWiseMenuRights w ON w.RoleId = r.Id AND w.SubMenuId = 93
WHERE u.DealerCode = @Dealer;

-- 2) is the login a dealer EMPLOYEE with own rights (/employee-rights)? Then those rows decide, not the role.
IF OBJECT_ID('dbo.DealerEmployeeMenuRight') IS NOT NULL
    SELECT e.Id AS EmployeeId, d.SubMenuId, d.Permission,
           CASE WHEN d.Permission & 32 = 32 THEN 'Y' ELSE 'N' END AS HasExport
    FROM dbo.EmployeeMaster e
    JOIN dbo.DealerEmployeeMenuRight d ON d.EmployeeId = e.Id AND d.SubMenuId = 93
    WHERE e.DealerCode = @Dealer;
