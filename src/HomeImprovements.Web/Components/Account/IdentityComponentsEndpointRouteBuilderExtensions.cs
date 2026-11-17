using Microsoft.AspNetCore.Antiforgery;
using Microsoft.AspNetCore.Http.Features;
using Microsoft.AspNetCore.Identity;

namespace Microsoft.AspNetCore.Routing;

internal static class IdentityComponentsEndpointRouteBuilderExtensions
{
    // Endpoints that the Identity Razor components in /Components/Account need.
    // Registration, external logins, passkeys and personal data download are intentionally not available.
    public static IEndpointConventionBuilder MapAdditionalIdentityEndpoints(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        var accountGroup = endpoints.MapGroup("/Account");

        // POST only, with a required antiforgery token, so another site can't sign anyone out.
        // The antiforgery middleware only records whether the token was valid; the endpoint has to enforce it.
        accountGroup.MapPost("/Logout", async (HttpContext context, SignInManager<ApplicationUser> signInManager) =>
        {
            if (context.Features.Get<IAntiforgeryValidationFeature>() is not { IsValid: true })
            {
                return Results.BadRequest("Neplatný nebo chybějící antiforgery token.");
            }

            await signInManager.SignOutAsync();
            return Results.LocalRedirect("~/Account/Login");
        })
        .WithMetadata(new RequireAntiforgeryTokenAttribute());

        return accountGroup;
    }
}
