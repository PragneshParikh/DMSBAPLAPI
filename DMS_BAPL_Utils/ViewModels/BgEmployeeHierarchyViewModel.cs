using System.Collections.Generic;

namespace DMS_BAPL_Utils.ViewModels
{
    /// <summary>One dealer directly assigned to an employee in the reporting hierarchy.</summary>
    public sealed record BgEmployeeHierarchyDealerViewModel(string DealerCode, string DealerName);

    /// <summary>An employee and their directly assigned dealers in the signed-in user's hierarchy.</summary>
    public sealed record BgEmployeeHierarchyEmployeeViewModel(
        int EmployeeId,
        string EmployeeCode,
        string EmployeeName,
        string? DesignationName,
        string? DepartmentName,
        int? ReportingToEmployeeId,
        int Level,
        bool IsCurrentEmployee,
        IReadOnlyList<BgEmployeeHierarchyDealerViewModel> Dealers);
}
