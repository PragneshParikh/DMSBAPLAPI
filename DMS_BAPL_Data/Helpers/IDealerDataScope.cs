using System.Collections.Generic;

namespace DMS_BAPL_Data.Helpers
{
    public interface IDealerDataScope
    {
        bool IsRestricted { get; }
        IReadOnlyCollection<string> DealerCodes { get; }
    }
}
