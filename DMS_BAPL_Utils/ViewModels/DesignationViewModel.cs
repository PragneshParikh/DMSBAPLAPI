using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DMS_BAPL_Utils.ViewModels
{
    public class DesignationViewModel
    {
        public int DesignationId { get; set; }

        public string? Abbreviation { get; set; }

        public string DesignationName { get; set; } = null!;

        public int? DepartmentId { get; set; }

        public string ApplicableTo { get; set; } = "BGEmployee";

        public bool IsActive { get; set; }

        public string? CreatedBy { get; set; }

        public DateTime CreatedDate { get; set; }

        public string? ModifiedBy { get; set; }

        public DateTime? ModifiedDate { get; set; }

    }
}
