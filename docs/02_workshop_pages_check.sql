-- 25.12.2026  Workshop pages in MenuMaster vs the action catalog. Expected: 80 pages with a path.
-- in_catalog = 0  -> the page uses the default actions (View / Add / Edit / Delete / Print / Export) - send me the list
SELECT m.Id, m.MenuName, m.PathName, m.ModuleName,
       CASE WHEN m.Id IN (3,5,7,8,23,24,29,33,36,37,40,42,51,53,54,55,56,58,63,64,66,73,74,75,76,77,85,91,92,93,98,99,100,106,111,112,113,115,116,117,123,125,126,129,136,137,140,142,145,146,147,148,149,151,152,153,154,155,156,157,158,159,160,161,162,166,167,169,170,171,172,175,178,179,180,181,182,183,184,188) THEN 1 ELSE 0 END AS in_catalog
FROM dbo.MenuMaster m
WHERE LOWER(m.ModuleName) = 'workshop' AND m.PathName IS NOT NULL
ORDER BY in_catalog, m.Id;
