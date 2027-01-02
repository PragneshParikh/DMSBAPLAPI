using DMS_BAPL_Data.Helpers;
using DMS_BAPL_Utils.Helpers;
using Microsoft.AspNetCore.Http;

namespace DMS_BAPL_Api.Helpers;

public sealed class HttpDealerDataScope : IDealerDataScope
{
    public HttpDealerDataScope(IHttpContextAccessor httpContextAccessor)
    {
        var context = httpContextAccessor.HttpContext;
        IsRestricted = context?.User.Identity?.IsAuthenticated == true &&
                       !GetUserInfoFromToken.GetUserGroup(context);

        if (!IsRestricted || context == null)
            return;

        DealerCodes = GetUserInfoFromToken.GetAllowedDealerCodes(context);
    }

    public bool IsRestricted { get; }
    public IReadOnlyCollection<string> DealerCodes { get; } = Array.Empty<string>();
}
