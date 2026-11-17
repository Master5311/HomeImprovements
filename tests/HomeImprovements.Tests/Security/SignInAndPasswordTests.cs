using System.Security.Claims;
using HomeImprovements.Tests.Infrastructure;
using HomeImprovements.Web.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace HomeImprovements.Tests.Security;

public class SignInAndPasswordTests : IDisposable
{
    private readonly IdentityTestHost _host = new();

    public void Dispose() => _host.Dispose();

    // ---- password policy ----

    [Theory]
    [InlineData("heslo1234", true)]
    [InlineData("abcdefg1", true)]       // exactly 8 characters, a digit, a lowercase letter
    [InlineData("abcdef1", false)]       // too short
    [InlineData("abcdefgh", false)]      // no digit
    [InlineData("12345678", false)]      // no lowercase letter
    public async Task PasswordPolicy(string password, bool allowed)
    {
        await using var scope = _host.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        var result = await users.CreateAsync(
            new ApplicationUser { UserName = "a@home.local", Email = "a@home.local", DisplayName = "A" }, password);

        Assert.Equal(allowed, result.Succeeded);
    }

    [Fact]
    public async Task PasswordErrors_AreInCzech()
    {
        await using var scope = _host.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();

        var result = await users.CreateAsync(
            new ApplicationUser { UserName = "a@home.local", Email = "a@home.local", DisplayName = "A" }, "abc");

        Assert.Contains(result.Errors, e => e.Description == "Heslo musí mít alespoň 8 znaků.");
        Assert.Contains(result.Errors, e => e.Description.StartsWith("Heslo musí obsahovat alespoň jednu číslici", StringComparison.Ordinal));
    }

    [Fact]
    public async Task DuplicateEmail_IsRejectedInCzech()
    {
        await _host.CreateUserAsync("jana@home.local");

        await using var scope = _host.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var result = await users.CreateAsync(
            new ApplicationUser { UserName = "JANA@home.local", Email = "JANA@home.local", DisplayName = "Druhá" }, "heslo1234");

        Assert.False(result.Succeeded);
        Assert.Contains(result.Errors, e => e.Description.Contains("už", StringComparison.Ordinal));
    }

    // ---- sign-in rules ----

    [Fact]
    public async Task ActiveUser_CanSignIn()
    {
        var user = await _host.CreateUserAsync();

        var result = await CheckPasswordAsync(user.Email!, "heslo1234");

        Assert.True(result.Succeeded);
    }

    [Fact]
    public async Task InactiveUser_IsNotAllowed_EvenWithTheCorrectPassword()
    {
        var user = await _host.CreateUserAsync(isActive: false);

        var result = await CheckPasswordAsync(user.Email!, "heslo1234");

        Assert.True(result.IsNotAllowed);
        Assert.False(result.Succeeded);
    }

    [Fact]
    public async Task WrongPassword_Fails()
    {
        var user = await _host.CreateUserAsync();

        var result = await CheckPasswordAsync(user.Email!, "spatne-heslo1");

        Assert.False(result.Succeeded);
        Assert.False(result.IsLockedOut);
    }

    [Fact]
    public async Task FiveWrongPasswords_LockTheAccount_EvenForTheCorrectPassword()
    {
        var user = await _host.CreateUserAsync();

        for (var i = 0; i < 4; i++)
        {
            Assert.False((await CheckPasswordAsync(user.Email!, "spatne-heslo1")).IsLockedOut);
        }

        Assert.True((await CheckPasswordAsync(user.Email!, "spatne-heslo1")).IsLockedOut);
        Assert.True((await CheckPasswordAsync(user.Email!, "heslo1234")).IsLockedOut);
    }

    [Fact]
    public async Task LockoutEnds_AfterFiveMinutes()
    {
        var user = await _host.CreateUserAsync();
        for (var i = 0; i < 5; i++)
        {
            await CheckPasswordAsync(user.Email!, "spatne-heslo1");
        }

        // The lockout end is stored with the real clock, so ask Identity what it is.
        await using var scope = _host.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var stored = await users.FindByIdAsync(user.Id);
        var remaining = stored!.LockoutEnd!.Value - DateTimeOffset.UtcNow;

        Assert.InRange(remaining, TimeSpan.FromMinutes(4), TimeSpan.FromMinutes(5));
    }

    [Fact]
    public async Task ExistingSession_IsRejected_WhenTheUserIsDeactivated()
    {
        var created = await _host.CreateUserAsync();
        await using var scope = _host.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var signIn = scope.ServiceProvider.GetRequiredService<SignInManager<ApplicationUser>>();

        var user = (await users.FindByIdAsync(created.Id))!;
        var principal = await signIn.CreateUserPrincipalAsync(user);
        Assert.NotNull(await signIn.ValidateSecurityStampAsync(principal));

        user.IsActive = false;
        await users.UpdateAsync(user);

        Assert.Null(await signIn.ValidateSecurityStampAsync(principal));
    }

    [Fact]
    public async Task ExistingSession_IsRejected_AfterAPasswordChange()
    {
        var created = await _host.CreateUserAsync();
        await using var scope = _host.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var signIn = scope.ServiceProvider.GetRequiredService<SignInManager<ApplicationUser>>();

        var user = (await users.FindByIdAsync(created.Id))!;
        var principal = await signIn.CreateUserPrincipalAsync(user);

        Assert.True((await users.ChangePasswordAsync(user, "heslo1234", "noveheslo99")).Succeeded);

        Assert.Null(await signIn.ValidateSecurityStampAsync(principal));
    }

    // ---- claims ----

    [Fact]
    public async Task Principal_CarriesIdDisplayNameAndRole()
    {
        var created = await _host.CreateUserAsync(role: AppRoles.Admin);
        await using var scope = _host.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var signIn = scope.ServiceProvider.GetRequiredService<SignInManager<ApplicationUser>>();

        var principal = await signIn.CreateUserPrincipalAsync((await users.FindByIdAsync(created.Id))!);

        Assert.Equal(created.Id, principal.FindFirstValue(ClaimTypes.NameIdentifier));
        Assert.Equal("Jana", principal.FindFirstValue(AppClaimTypes.DisplayName));
        Assert.True(principal.IsInRole(AppRoles.Admin));
    }

    private async Task<SignInResult> CheckPasswordAsync(string email, string password)
    {
        await using var scope = _host.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var signIn = scope.ServiceProvider.GetRequiredService<SignInManager<ApplicationUser>>();
        var user = await users.FindByEmailAsync(email);
        return await signIn.CheckPasswordSignInAsync(user!, password, lockoutOnFailure: true);
    }
}
