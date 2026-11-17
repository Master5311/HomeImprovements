using System.Security.Claims;
using Microsoft.AspNetCore.Components.Authorization;

namespace HomeImprovements.Web.Security;

/// <summary>The signed-in user as seen by services and components.</summary>
public sealed record CurrentUser(string UserId, string DisplayName, bool IsAdmin)
{
    /// <summary>Returns null when the principal isn't an authenticated user.</summary>
    public static CurrentUser? FromPrincipal(ClaimsPrincipal? principal)
    {
        if (principal?.Identity?.IsAuthenticated != true)
        {
            return null;
        }

        var userId = principal.FindFirstValue(ClaimTypes.NameIdentifier);
        if (string.IsNullOrEmpty(userId))
        {
            return null;
        }

        var displayName = principal.FindFirstValue(AppClaimTypes.DisplayName)
            ?? principal.Identity.Name
            ?? userId;

        return new CurrentUser(userId, displayName, principal.IsInRole(AppRoles.Admin));
    }
}

/// <summary>
/// The only trusted source of "who is calling" for business logic. Services must take the user id
/// from here and never from a parameter the client controls.
/// </summary>
public interface ICurrentUserService
{
    /// <summary>The signed-in user, or null when nobody is signed in.</summary>
    Task<CurrentUser?> GetAsync();

    /// <summary>The signed-in user. Throws <see cref="UnauthorizedAccessException"/> when nobody is signed in.</summary>
    Task<CurrentUser> GetRequiredAsync();
}

public sealed class CurrentUserService(AuthenticationStateProvider authenticationStateProvider) : ICurrentUserService
{
    public async Task<CurrentUser?> GetAsync()
    {
        var state = await authenticationStateProvider.GetAuthenticationStateAsync();
        return CurrentUser.FromPrincipal(state.User);
    }

    public async Task<CurrentUser> GetRequiredAsync()
        => await GetAsync() ?? throw new UnauthorizedAccessException("Uživatel není přihlášen.");
}
