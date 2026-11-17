using System.Security.Claims;
using HomeImprovements.Web.Security;
using Microsoft.AspNetCore.Components.Authorization;

namespace HomeImprovements.Tests.Security;

public class CurrentUserTests
{
    private static ClaimsPrincipal Principal(params Claim[] claims) =>
        new(new ClaimsIdentity(claims, authenticationType: "test"));

    [Fact]
    public void AuthenticatedMember_IsMappedFromClaims()
    {
        var user = CurrentUser.FromPrincipal(Principal(
            new Claim(ClaimTypes.NameIdentifier, "u1"),
            new Claim(AppClaimTypes.DisplayName, "Jana")));

        Assert.Equal(new CurrentUser("u1", "Jana", IsAdmin: false), user);
    }

    [Fact]
    public void AdminRole_SetsIsAdmin()
    {
        var user = CurrentUser.FromPrincipal(Principal(
            new Claim(ClaimTypes.NameIdentifier, "u1"),
            new Claim(ClaimTypes.Role, AppRoles.Admin)));

        Assert.True(user!.IsAdmin);
    }

    [Fact]
    public void WithoutDisplayNameClaim_FallsBackToUserName()
    {
        var user = CurrentUser.FromPrincipal(Principal(
            new Claim(ClaimTypes.NameIdentifier, "u1"),
            new Claim(ClaimTypes.Name, "jana@home.local")));

        Assert.Equal("jana@home.local", user!.DisplayName);
    }

    [Fact]
    public void Anonymous_ReturnsNull()
    {
        Assert.Null(CurrentUser.FromPrincipal(new ClaimsPrincipal(new ClaimsIdentity())));
        Assert.Null(CurrentUser.FromPrincipal(null));
    }

    [Fact]
    public void AuthenticatedWithoutUserId_ReturnsNull()
    {
        Assert.Null(CurrentUser.FromPrincipal(Principal(new Claim(AppClaimTypes.DisplayName, "Jana"))));
    }

    [Fact]
    public async Task Service_ReadsTheUserFromTheAuthenticationState()
    {
        var service = new CurrentUserService(new FixedAuthenticationStateProvider(Principal(
            new Claim(ClaimTypes.NameIdentifier, "u1"),
            new Claim(AppClaimTypes.DisplayName, "Jana"))));

        Assert.Equal("u1", (await service.GetRequiredAsync()).UserId);
    }

    [Fact]
    public async Task Service_WhenSignedOut_GetReturnsNullAndGetRequiredThrows()
    {
        var service = new CurrentUserService(new FixedAuthenticationStateProvider(new ClaimsPrincipal(new ClaimsIdentity())));

        Assert.Null(await service.GetAsync());
        await Assert.ThrowsAsync<UnauthorizedAccessException>(service.GetRequiredAsync);
    }

    private sealed class FixedAuthenticationStateProvider(ClaimsPrincipal principal) : AuthenticationStateProvider
    {
        public override Task<AuthenticationState> GetAuthenticationStateAsync() => Task.FromResult(new AuthenticationState(principal));
    }
}
