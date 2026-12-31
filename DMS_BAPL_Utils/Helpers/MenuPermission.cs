// DMS_BAPL_Utils\Helpers\MenuPermission.cs
// 25.12.2026 Action-level rights. RoleWiseMenuRights.Permission / BgEmployeeMenuRight.Permission stay ONE int per page;
// bits 1-16 are the existing View / Add / Edit / Delete / Print, the higher bits are new page-specific actions.
// The catalog lists, per MenuMaster page (SubMenuId), ONLY the actions that page really has - it was built by scanning
// every Workshop page's buttons (see docs/workshop-action-audit.xlsx). Role Menu Rights shows only those actions, the
// save keeps only those bits, and the server filter checks them.
namespace DMS_BAPL_Utils.Helpers
{
    public static class MenuPermission
    {
        public const int View = 1;
        public const int Create = 2;      // Add / New / Save of a new record
        public const int Edit = 4;        // Edit / Update / Save of an existing record
        public const int Delete = 8;
        public const int Print = 16;      // Print / PDF
        public const int Export = 32;     // Excel / download
        public const int Import = 64;     // Import / Upload / ERP sync
        public const int Approve = 128;
        public const int Reject = 256;
        public const int JobSearch = 512;
        public const int Dispatch = 1024;
        public const int Verify = 2048;

        /// <summary>bits 1-16: pages that are not in the catalog keep exactly the old five rights</summary>
        public const int Legacy = View | Create | Edit | Delete | Print;
        public const int All = int.MaxValue;   // every bit, incl. page-specific extras

        /// <summary>25.12.2026 page-specific buttons (Service Schedule, PDI Checklist, Insurance ...) use bits 4096, 8192, 16384 ...;
        /// what each bit means is set per page in MenuActionCatalog (Extras).</summary>
        public const int Extra1 = 4096, Extra2 = 8192, Extra3 = 16384, Extra4 = 32768, Extra5 = 65536, Extra6 = 131072;

        public static readonly (int Bit, string Key, string Label)[] Actions =
        {
            (View, "view", "View"), (Create, "create", "Add"), (Edit, "edit", "Edit"), (Delete, "delete", "Delete"),
            (Print, "print", "Print"), (Export, "export", "Export"), (Import, "import", "Import"), (Approve, "approve", "Approve"),
            (Reject, "reject", "Reject"), (JobSearch, "jobsearch", "Job Search"), (Dispatch, "dispatch", "Dispatch"), (Verify, "verify", "Verify")
        };

        /// <summary>
        /// A new bit asked for on a page that does not offer it (not in the catalog, or catalog without that action) falls back
        /// to the old right that covered it before 25.12.2026 - so nothing that worked yesterday is blocked by mistake.
        /// </summary>
        public static int LegacyFallback(int bit) => bit switch
        {
            Export => Print | Export,
            Import => Create | Import,
            Approve or Reject or Verify or Dispatch => Edit | bit,
            JobSearch => View | JobSearch,
            _ => bit
        };

        /// <summary>Actions this page offers (mask). Pages outside the catalog: the old five + Export.</summary>
        public static int Available(int subMenuId)
        {
            // 29.12.2026 a sub-screen offers the same actions / page buttons as its page
            if (MenuActionCatalog.ScreenParents.TryGetValue(subMenuId, out var parent)) subMenuId = parent;
            return MenuActionCatalog.Pages.TryGetValue(subMenuId, out var p) ? (p.Mask | View | p.ExtraMask) : (Legacy | Export);
        }
    }

    /// <summary>a page-specific button with its own right (label as on the button)</summary>
    public sealed record MenuExtraAction(int Bit, string Label);

    public sealed record MenuActionPage(string Path, int Mask, MenuExtraAction[]? Extras = null)
    {
        public int ExtraMask => Extras?.Aggregate(0, (m, e) => m | e.Bit) ?? 0;
    }

    public static class MenuActionCatalog
    {
        /// <summary>29.12.2026 sub-screen (MenuMaster.IsScreen) -> its page; filled from the database by ScreenMap</summary>
        public static volatile IReadOnlyDictionary<int, int> ScreenParents = new Dictionary<int, int>();

        // SubMenuId (MenuMaster.Id = Angular route data[0]) -> path, available actions mask.  Generated 25.12.2026.
        public static readonly IReadOnlyDictionary<int, MenuActionPage> Pages = new Dictionary<int, MenuActionPage>
        {
            // 29.12.2026 sub-page scan: actions used by buttons on detail / add / edit screens of a page were missing here,
            // so the box could not be ticked (Parts Inward detail Save = Edit, EBW invoice Edit, Warranty Packaging Edit/Delete ...)
            [3] = new("/location-master", 101, new MenuExtraAction[] { new(MenuPermission.Extra1, "Sync ERP") }),
            [5] = new("/workshop/item-master", 103),
            [7] = new("/api-tracking", 33, new MenuExtraAction[] { new(MenuPermission.Extra1, "View Payload") }),
            [8] = new("/battery-capacity-master", 39),
            // 29.12.2026 Lot Inspection: list View + Excel; double-click to open /lot-inspection-details/:invoiceNo and its Save
            // are separate rights (were both Edit)
            [18] = new("/lotinspection", 33, new MenuExtraAction[] { new(MenuPermission.Extra1, "Open inspection details"), new(MenuPermission.Extra2, "Save inspection (details page)") }),
            [23] = new("/job-card", 31, new MenuExtraAction[] { new(MenuPermission.Extra1, "Service Schedule"), new(MenuPermission.Extra2, "FFIR"), new(MenuPermission.Extra3, "PDI Checklist"), new(MenuPermission.Extra4, "Search chassis across all dealers"), new(MenuPermission.Extra5, "Change customer ledger"), new(MenuPermission.Extra6, "Add Job customer") }),
            [24] = new("/kit-creation", 39),
            [29] = new("/material-transfer", 559),
            [33] = new("/parts-po-list", 551),
            [36] = new("/modelwise-service-schedule", 15),
            [37] = new("/extended-battery-warranty", 39),
            [40] = new("/ffirlisting", 31),
            [42] = new("/job-card-report", 33),
            [51] = new("/repair-bill", 575, new MenuExtraAction[] { new(MenuPermission.Extra1, "Insurance"), new(MenuPermission.Extra2, "Discount") }),
            [53] = new("/circular", 7, new MenuExtraAction[] { new(MenuPermission.Extra1, "Circular Permission") }),
            [54] = new("/labour-master-import", 99),
            [55] = new("/labour-rate-master", 37),
            [56] = new("/complaint-master", 39),
            [58] = new("/stock-summary-detail", 33),
            [63] = new("/department-master", 47),
            [64] = new("/designation-master", 47),
            // 28.12.2026 job masters: Add / Edit (incl. Job Category) / Delete / Excel export
            [68] = new("/job-type-master", 47),
            [69] = new("/service-head-master", 47),
            [70] = new("/service-type-master", 47),
            [71] = new("/job-source-master", 47),
            [66] = new("/free-service-claim", 55, new MenuExtraAction[] { new(MenuPermission.Extra1, "Generate Invoice") }),
            [73] = new("/vehicle-info", 5),
            [74] = new("/warranty-job-card-claim", 575),
            [75] = new("/role-master", 47),
            [76] = new("/bgemployee-master", 47),
            [77] = new("/counter-bill", 63, new MenuExtraAction[] { new(MenuPermission.Extra1, "Discount") }),
            [85] = new("/stock-adjustment", 111),
            [91] = new("/material-transfer-report", 33),
            [92] = new("/repair-bill-report", 33),
            [93] = new("/parts-stock-details", 33),
            [98] = new("/estimate", 55, new MenuExtraAction[] { new(MenuPermission.Extra1, "Insurance"), new(MenuPermission.Extra2, "Email Estimate") }),
            [99] = new("/parts-inward", 47),
            [100] = new("/bg-role-master", 47),
            [106] = new("/ebw-invoice", 15, new MenuExtraAction[] { new(MenuPermission.Extra1, "Discount"), new(MenuPermission.Extra2, "Search chassis across all dealers") }),
            [111] = new("/ebw-report", 63),
            [112] = new("/warranty-order", 47),
            [113] = new("/warranty-invoice", 63),
            [115] = new("/uw-line-item", 397),
            [116] = new("/warranty-packaging", 63),
            [117] = new("/dispatch-master", 47),
            [123] = new("/warranty-register", 33),
            [125] = new("/department-master", 47),
            [126] = new("/designation-master", 47),
            [129] = new("/warranty-dispatch", 1065),
            [136] = new("/stock-adjustment-report", 45),
            [137] = new("/vehicle-sale-import", 105),
            [140] = new("/vehicle-dispatch-import", 1129),
            [142] = new("/", 1),
            [145] = new("/bg-free-service", 389),
            [146] = new("/jobcard-servicehistory-import", 105),
            [147] = new("/service-history", 49),
            [148] = new("/job-data", 33),
            [149] = new("/line-order-report", 33),
            [151] = new("/historical-repair-bill", 33),
            [152] = new("/historical-material-transfer", 33),
            [153] = new("/add-local-parts", 39),
            [154] = new("/historical-job-report", 33),
            [155] = new("/historical-vehicle-warranty", 33),
            [156] = new("/parts-d2d", 111),
            [157] = new("/historical-zero-hours-job-data", 33),
            [158] = new("/parts-d2d-report", 33),
            [159] = new("/new-zero-hours", 33, new MenuExtraAction[] { new(MenuPermission.Extra1, "Sync") }),
            [160] = new("/b2bjobcards", 7, new MenuExtraAction[] { new(MenuPermission.Extra1, "Service Schedule"), new(MenuPermission.Extra2, "FFIR"), new(MenuPermission.Extra3, "Search chassis across all dealers"), new(MenuPermission.Extra4, "Change customer ledger"), new(MenuPermission.Extra5, "Add Job customer") }),
            [161] = new("/ffir-verification", 417),
            [162] = new("/ffir-report", 33),
            [166] = new("/historical-free-service-claim-report", 33),
            [167] = new("/old-service-reminder", 97),
            [169] = new("/new-free-service-claim-report", 33),
            [170] = new("/service-reminder", 97),
            [171] = new("/historical-dealer-invoice-report", 33),
            [172] = new("/item-ledger", 33),
            [175] = new("/part-dispatch-report", 33),
            [178] = new("/b2c-jobcard-dashboard", 1),
            [179] = new("/b2b-jobcard-dashboard", 1),
            [180] = new("/b2b-repair-bill-list", 33),
            [181] = new("/b2b-material-transfer", 33),
            [182] = new("/stock-aging-movement", 33),
            [183] = new("/fast-slow-moving-parts", 33),
            [184] = new("/dc-info", 47),
            [188] = new("/dealer-challan-approval", 429, new MenuExtraAction[] { new(MenuPermission.Extra1, "Send to General Manager") }),
            // 28.12.2026 Dealer Employee Rights: View, Save (Edit), "Use location role" (Delete)
            [189] = new("/employee-rights", 13),
            // B2B historical reports: View + Excel export
            [190] = new("/historical-b2b-job-report", 33),
            [191] = new("/historical-b2b-material-transfer", 33),
            [192] = new("/historical-b2b-repair-bill", 33),
            // B2B Priority Master: Add / Edit / Delete
            [194] = new("/b2b-priority-master", 15),
        };
    }
}
