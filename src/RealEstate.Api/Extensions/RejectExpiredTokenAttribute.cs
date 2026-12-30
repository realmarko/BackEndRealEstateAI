using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace RealEstate.Api.Extensions;

// For public endpoints that give registered users more: a signed-in visitor whose access token expired
// would otherwise be served as anonymous without noticing. The 401 makes the app refresh it and retry.
[AttributeUsage(AttributeTargets.Method)]
public sealed class RejectExpiredTokenAttribute : Attribute, IAuthorizationFilter
{
    public void OnAuthorization(AuthorizationFilterContext context)
    {
        if (context.HttpContext.Request.Headers.Authorization.Count > 0 && context.HttpContext.User.Identity?.IsAuthenticated != true)
            context.Result = new UnauthorizedResult();
    }
}
