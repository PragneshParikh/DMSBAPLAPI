using DMS_BAPL_Data.DBModels;
using DMS_BAPL_Data.CustomModel;
using DMS_BAPL_Data.Repositories.BgEmployeeMasterRepo;
using DMS_BAPL_Data.Repositories.EmployeeMasterRepo;
using DMS_BAPL_Utils.ViewModels;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DMS_BAPL_Data.Services.EmployeeMasterService
{
    public interface IEmployeeService
    {
        Task<IEnumerable<EmployeeMaster>> Get();
        Task<PagedResponse<EmployeeMaster>> GetPaged(int pageIndex, int pageSize, string? dealerCode, string? searchTerm);
        Task<EmployeeMaster?> GetEmployeeById(int id);
        Task<int> CreateNewUser(EmployeeMaster employeeMaster);

        Task<int> UpdateEmployee(EmployeeMaster employeeMaster);
        Task<EmployeeMaster?> GetEmployeeByEmail(string email);
        Task<List<EmployeeDesignationWiseViewModel>> GetEmployeesByDesignation(string? dealerCode, string designation);
        Task<IEnumerable<EmployeeRoleMapping>> GetRoleMappings(int employeeId);
        Task<byte[]> DownloadEmployeeExcel(string? dealerCode);
        Task<List<EmployeeMenuGroupViewModel>> GetMenuForRolesAsync(List<string> roleIds);
        Task<EmployeeMaster?> GetEmployeeByLocationLoginId(string locationLoginId);
    }
}
