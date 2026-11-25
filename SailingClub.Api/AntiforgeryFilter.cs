using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
namespace SailingClub.Api;

/// <summary>
/// Validates the antiforgery token on every unsafe request (POST/PUT/PATCH/DELETE).
/// AddControllers() does not register the built-in AutoValidateAntiforgeryToken filter
/// (it lives in the Views feature set), so this API-friendly version replaces it.
/// Server-to-server endpoints that verify the caller another way (e.g. a signed webhook) opt out with [IgnoreAntiforgeryToken].
/// </summary>
public class AntiforgeryFilter(IAntiforgery antiforgery) : IAsyncAuthorizationFilter
{
    public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
    {
        var method = context.HttpContext.Request.Method;
        if (HttpMethods.IsGet(method) || HttpMethods.IsHead(method) || HttpMethods.IsOptions(method) || HttpMethods.IsTrace(method))
            return;
        if (context.ActionDescriptor.EndpointMetadata.OfType<IgnoreAntiforgeryTokenAttribute>().Any())
            return;
        try { await antiforgery.ValidateRequestAsync(context.HttpContext); }
        catch (AntiforgeryValidationException)
        {
            context.Result = new ObjectResult(new ProblemDetails
            { Status = 400, Title = "Security token missing or expired. Refresh the page and try again." })
            { StatusCode = 400 };
        }
    }
}
