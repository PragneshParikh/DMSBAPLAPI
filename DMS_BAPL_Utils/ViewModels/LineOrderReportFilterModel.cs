using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DMS_BAPL_Utils.ViewModels
{
    public class LineOrderReportFilterModel
    {
        public string LineType { get; set; } = "All";      // "All" | "Labour" | "Part" 
        public string? DealerCode { get; set; }
        public string? ChassisNo { get; set; }
        public DateTime? FromDate { get; set; }
        public DateTime? ToDate { get; set; }
        public int PageIndex { get; set; } = 1;
        public int PageSize { get; set; } = 10;
    }
}