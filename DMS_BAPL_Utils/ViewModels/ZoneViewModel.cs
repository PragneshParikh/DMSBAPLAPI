using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;

namespace DMS_BAPL_Utils.ViewModels
{
    public class ZoneViewModel
    {
        public int Id { get; set; }
        public string Zone { get; set; }
        public bool? IsActive { get; set; } = true;
    }

    public class HierarchyZoneOptionViewModel
    {
        public string Zone { get; set; } = string.Empty;
        public List<int> ZoneMasterIds { get; set; } = new();
    }
}
