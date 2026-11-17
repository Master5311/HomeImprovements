using HomeImprovements.Tests.Infrastructure;
using HomeImprovements.Web.Data;
using HomeImprovements.Web.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.DependencyInjection;

namespace HomeImprovements.Tests.Services;

public class UserAdminServiceTests : IDisposable
{
    private readonly IdentityTestHost _host = new();

    public void Dispose() => _host.Dispose();

    // ---- helpers ----

    /// <summary>An admin account, plus a service acting as that admin.</summary>
    private async Task<(ApplicationUser Admin, UserAdminService Service)> AdminAsync(string email = "admin@home.local")
    {
        var admin = await _host.CreateUserAsync(email, role: AppRoles.Admin);
        return (admin, _host.CreateUserAdminService(admin.Id));
    }

    private async Task<T> WithUsersAsync<T>(Func<UserManager<ApplicationUser>, Task<T>> action)
    {
        await using var scope = _host.CreateScope();
        return await action(scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>());
    }

    private async Task<SignInResult> CheckPasswordAsync(string email, string password)
    {
        await using var scope = _host.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var signIn = scope.ServiceProvider.GetRequiredService<SignInManager<ApplicationUser>>();
        return await signIn.CheckPasswordSignInAsync((await users.FindByEmailAsync(email))!, password, lockoutOnFailure: false);
    }

    private async Task<DomainException> AssertRefusedAsync(Func<Task> action, string expectedPart)
    {
        var ex = await Assert.ThrowsAsync<DomainException>(action);
        Assert.Contains(expectedPart, ex.Message);
        return ex;
    }

    // ---- who may call ----

    [Fact]
    public async Task Member_IsNotAllowed_ToDoAnything()
    {
        var member = await _host.CreateUserAsync("jana@home.local");
        var service = _host.CreateUserAdminService(member.Id, cookieSaysAdmin: true); // even a forged "admin" claim

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.GetUsersAsync());
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.CreateUserAsync(new("A", "a@home.local", "heslo1234", false)));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.SetActiveAsync(member.Id, false));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.ResetPasswordAsync(member.Id, "novyheslo1"));
    }

    [Fact]
    public async Task SignedOut_IsNotAllowed()
    {
        var service = new UserAdminService(_host.ScopeFactory, new FakeCurrentUser(null), _host.Time, _host.Notifier);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.GetUsersAsync());
    }

    [Fact]
    public async Task DemotedAdmin_WithAStaleCookie_IsNotAllowed()
    {
        var (admin, _) = await AdminAsync();
        var (_, otherAdminService) = await AdminAsync("druhy@home.local");
        await otherAdminService.UpdateUserAsync(new(admin.Id, "Jana", "admin@home.local", IsAdmin: false));

        var staleService = _host.CreateUserAdminService(admin.Id, cookieSaysAdmin: true);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => staleService.GetUsersAsync());
    }

    [Fact]
    public async Task DeactivatedAdmin_WithAStaleCookie_IsNotAllowed()
    {
        var (admin, _) = await AdminAsync();
        var (_, otherAdminService) = await AdminAsync("druhy@home.local");
        await otherAdminService.SetActiveAsync(admin.Id, false);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => _host.CreateUserAdminService(admin.Id).GetUsersAsync());
    }

    // ---- list ----

    [Fact]
    public async Task List_ShowsRoleStatusAndLastEntry_InCzechAlphabeticalOrder()
    {
        var (admin, service) = await AdminAsync("admin@home.local");
        var cyril = await service.CreateUserAsync(new("Cyril", "cyril@home.local", "heslo1234", false));
        var cech = await service.CreateUserAsync(new("Čech", "cech@home.local", "heslo1234", false));
        await service.SetActiveAsync(cyril.Id, false);

        var completedAt = new DateTime(2026, 11, 16, 18, 30, 0, DateTimeKind.Utc);
        await using (var scope = _host.CreateScope())
        {
            var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
            var activity = new Activity { Name = "Vysávání", StoryPoints = 3, CreatedAtUtc = completedAt };
            db.Activities.Add(activity);
            db.ActivityCompletions.AddRange(
                new ActivityCompletion { UserId = cech.Id, Activity = activity, StoryPoints = 3, CompletedAtUtc = completedAt.AddDays(-2), CreatedAtUtc = completedAt },
                new ActivityCompletion { UserId = cech.Id, Activity = activity, StoryPoints = 3, CompletedAtUtc = completedAt, CreatedAtUtc = completedAt });
            await db.SaveChangesAsync();
        }

        var list = await service.GetUsersAsync();

        Assert.Equal(["Cyril", "Čech", "Jana"], list.Select(u => u.DisplayName)); // in Czech, "Č" follows "C"

        var czech = list.Single(u => u.Id == cech.Id);
        Assert.Equal(completedAt, czech.LastCompletionUtc);
        Assert.False(czech.IsAdmin);
        Assert.True(czech.IsActive);

        Assert.False(list.Single(u => u.Id == cyril.Id).IsActive);
        Assert.Null(list.Single(u => u.Id == cyril.Id).LastCompletionUtc);
        Assert.True(list.Single(u => u.Id == admin.Id).IsAdmin);
    }

    // ---- create ----

    [Fact]
    public async Task Create_MakesAMember_WhoCanSignIn()
    {
        var (_, service) = await AdminAsync();

        var created = await service.CreateUserAsync(new("  Jana Nováková  ", "  jana@home.local ", "heslo1234", IsAdmin: false));

        Assert.Equal("Jana Nováková", created.DisplayName);
        Assert.Equal("jana@home.local", created.Email);
        Assert.True(created.IsActive);
        Assert.False(created.IsAdmin);
        Assert.Equal(_host.Time.GetUtcNow().UtcDateTime, created.CreatedAtUtc);

        Assert.True((await CheckPasswordAsync("jana@home.local", "heslo1234")).Succeeded);
        var stored = await WithUsersAsync(u => u.FindByEmailAsync("jana@home.local"));
        Assert.Equal("jana@home.local", stored!.UserName);
        Assert.False(await WithUsersAsync(u => u.IsInRoleAsync(stored, AppRoles.Admin)));
    }

    [Fact]
    public async Task Create_CanMakeAnAdmin()
    {
        var (_, service) = await AdminAsync();

        var created = await service.CreateUserAsync(new("Petr", "petr@home.local", "heslo1234", IsAdmin: true));

        Assert.True(created.IsAdmin);
        var stored = await WithUsersAsync(u => u.FindByIdAsync(created.Id));
        Assert.True(await WithUsersAsync(u => u.IsInRoleAsync(stored!, AppRoles.Admin)));
    }

    [Theory]
    [InlineData("jana@home.local")]
    [InlineData("JANA@HOME.LOCAL")]
    public async Task Create_RefusesAnEmailThatIsTaken_InCzech(string email)
    {
        var (_, service) = await AdminAsync();
        await service.CreateUserAsync(new("Jana", "jana@home.local", "heslo1234", false));

        await AssertRefusedAsync(
            () => service.CreateUserAsync(new("Druhá", email, "heslo1234", false)),
            "už používá jiný uživatel");
    }

    [Theory]
    [InlineData("", "jana@home.local", "Zadejte jméno.")]
    [InlineData("   ", "jana@home.local", "Zadejte jméno.")]
    [InlineData("Jana", "", "Zadejte platný e-mail.")]
    [InlineData("Jana", "neni-email", "Zadejte platný e-mail.")]
    [InlineData("Jana", "jana@", "Zadejte platný e-mail.")]
    public async Task Create_ValidatesNameAndEmail(string name, string email, string expected)
    {
        var (_, service) = await AdminAsync();

        await AssertRefusedAsync(() => service.CreateUserAsync(new(name, email, "heslo1234", false)), expected);
    }

    [Fact]
    public async Task Create_RefusesATooLongName()
    {
        var (_, service) = await AdminAsync();

        await AssertRefusedAsync(
            () => service.CreateUserAsync(new(new string('x', 101), "jana@home.local", "heslo1234", false)),
            "nejvýše 100 znaků");
    }

    [Theory]
    [InlineData("kratke1", "alespoň 8 znaků")]
    [InlineData("bezcislic", "číslici")]
    [InlineData("", "alespoň 8 znaků")]
    public async Task Create_RefusesAWeakPassword_InCzech_AndCreatesNothing(string password, string expected)
    {
        var (_, service) = await AdminAsync();

        await AssertRefusedAsync(() => service.CreateUserAsync(new("Jana", "jana@home.local", password, false)), expected);

        Assert.Null(await WithUsersAsync(u => u.FindByEmailAsync("jana@home.local")));
    }

    // ---- update ----

    [Fact]
    public async Task Update_ChangesNameAndEmail_AndTheNewEmailIsTheSignInName()
    {
        var (_, service) = await AdminAsync();
        var jana = await service.CreateUserAsync(new("Jana", "jana@home.local", "heslo1234", false));

        var updated = await service.UpdateUserAsync(new(jana.Id, "Jana Nováková", "nova@home.local", false));

        Assert.Equal("Jana Nováková", updated.DisplayName);
        Assert.Equal("nova@home.local", updated.Email);
        Assert.True((await CheckPasswordAsync("nova@home.local", "heslo1234")).Succeeded);
        Assert.Null(await WithUsersAsync(u => u.FindByEmailAsync("jana@home.local")));
    }

    [Fact]
    public async Task Update_RefusesAnEmailThatBelongsToSomeoneElse()
    {
        var (_, service) = await AdminAsync();
        await service.CreateUserAsync(new("Jana", "jana@home.local", "heslo1234", false));
        var petr = await service.CreateUserAsync(new("Petr", "petr@home.local", "heslo1234", false));

        await AssertRefusedAsync(
            () => service.UpdateUserAsync(new(petr.Id, "Petr", "jana@home.local", false)),
            "už používá jiný uživatel");
    }

    [Fact]
    public async Task Update_AllowsKeepingTheOwnEmail_AndChangingOnlyItsCase()
    {
        var (_, service) = await AdminAsync();
        var jana = await service.CreateUserAsync(new("Jana", "jana@home.local", "heslo1234", false));

        var updated = await service.UpdateUserAsync(new(jana.Id, "Jana", "jana@home.local", false));

        Assert.Equal("jana@home.local", updated.Email);
    }

    [Fact]
    public async Task Update_CanPromoteAMember_AndEndsTheirOldSessions()
    {
        var (_, service) = await AdminAsync();
        var jana = await service.CreateUserAsync(new("Jana", "jana@home.local", "heslo1234", false));
        var oldSession = await SessionOfAsync(jana.Id);

        var updated = await service.UpdateUserAsync(new(jana.Id, "Jana", "jana@home.local", IsAdmin: true));

        Assert.True(updated.IsAdmin);
        Assert.False(await SessionIsStillValidAsync(oldSession)); // she signs in again and gets the admin role
    }

    [Fact]
    public async Task Update_CanDemoteAnotherAdmin_WhenAnActiveAdminRemains()
    {
        var (_, service) = await AdminAsync();
        var petr = await service.CreateUserAsync(new("Petr", "petr@home.local", "heslo1234", IsAdmin: true));
        var oldSession = await SessionOfAsync(petr.Id);

        var updated = await service.UpdateUserAsync(new(petr.Id, "Petr", "petr@home.local", IsAdmin: false));

        Assert.False(updated.IsAdmin);
        Assert.False(await SessionIsStillValidAsync(oldSession)); // an old "admin" session must not survive the demotion
    }

    [Fact]
    public async Task Update_RefusesToRemoveTheAdminRoleFromYourself()
    {
        var (admin, service) = await AdminAsync();
        await service.CreateUserAsync(new("Petr", "petr@home.local", "heslo1234", IsAdmin: true)); // another admin exists

        await AssertRefusedAsync(
            () => service.UpdateUserAsync(new(admin.Id, "Jana", "admin@home.local", IsAdmin: false)),
            "sami sobě");
    }

    [Fact]
    public async Task Update_UnknownUser_IsRefused()
    {
        var (_, service) = await AdminAsync();

        await AssertRefusedAsync(() => service.UpdateUserAsync(new("does-not-exist", "X", "x@home.local", false)), "nebyl nalezen");
    }

    // ---- reset password ----

    [Fact]
    public async Task ResetPassword_SetsTheNewPassword_AndEndsOpenSessions()
    {
        var (_, service) = await AdminAsync();
        var jana = await service.CreateUserAsync(new("Jana", "jana@home.local", "heslo1234", false));
        var oldSession = await SessionOfAsync(jana.Id);

        await service.ResetPasswordAsync(jana.Id, "noveheslo77");

        Assert.True((await CheckPasswordAsync("jana@home.local", "noveheslo77")).Succeeded);
        Assert.False((await CheckPasswordAsync("jana@home.local", "heslo1234")).Succeeded);
        Assert.False(await SessionIsStillValidAsync(oldSession));
    }

    [Fact]
    public async Task ResetPassword_RefusesAWeakPassword_InCzech_AndKeepsTheOldOne()
    {
        var (_, service) = await AdminAsync();
        var jana = await service.CreateUserAsync(new("Jana", "jana@home.local", "heslo1234", false));

        await AssertRefusedAsync(() => service.ResetPasswordAsync(jana.Id, "abc"), "alespoň 8 znaků");

        Assert.True((await CheckPasswordAsync("jana@home.local", "heslo1234")).Succeeded);
    }

    [Fact]
    public async Task ResetPassword_AlsoUnlocksAnAccountLockedByWrongPasswords()
    {
        var (_, service) = await AdminAsync();
        var jana = await service.CreateUserAsync(new("Jana", "jana@home.local", "heslo1234", false));
        await WithUsersAsync(async users =>
        {
            var user = (await users.FindByIdAsync(jana.Id))!;
            await users.SetLockoutEndDateAsync(user, DateTimeOffset.UtcNow.AddMinutes(5));
            await users.AccessFailedAsync(user);
            return 0;
        });

        await service.ResetPasswordAsync(jana.Id, "noveheslo77");

        var stored = await WithUsersAsync(u => u.FindByIdAsync(jana.Id));
        Assert.Null(stored!.LockoutEnd);
        Assert.Equal(0, stored.AccessFailedCount);
    }

    [Fact]
    public async Task ResetPassword_DoesNotUnlockADeactivatedUser()
    {
        var (_, service) = await AdminAsync();
        var jana = await service.CreateUserAsync(new("Jana", "jana@home.local", "heslo1234", false));
        await service.SetActiveAsync(jana.Id, false);

        await service.ResetPasswordAsync(jana.Id, "noveheslo77");

        var stored = await WithUsersAsync(u => u.FindByIdAsync(jana.Id));
        Assert.Equal(DateTimeOffset.MaxValue, stored!.LockoutEnd);
        Assert.True((await CheckPasswordAsync("jana@home.local", "noveheslo77")).IsNotAllowed);
    }

    // ---- deactivate / activate ----

    [Fact]
    public async Task Deactivate_BlocksSignIn_AndEndsOpenSessions()
    {
        var (_, service) = await AdminAsync();
        var jana = await service.CreateUserAsync(new("Jana", "jana@home.local", "heslo1234", false));
        var oldSession = await SessionOfAsync(jana.Id);

        await service.SetActiveAsync(jana.Id, false);

        Assert.True((await CheckPasswordAsync("jana@home.local", "heslo1234")).IsNotAllowed);
        Assert.False(await SessionIsStillValidAsync(oldSession));
        var stored = await WithUsersAsync(u => u.FindByIdAsync(jana.Id));
        Assert.False(stored!.IsActive);
        Assert.Equal(DateTimeOffset.MaxValue, stored.LockoutEnd);
    }

    [Fact]
    public async Task Activate_RestoresSignIn_AndClearsTheLockout()
    {
        var (_, service) = await AdminAsync();
        var jana = await service.CreateUserAsync(new("Jana", "jana@home.local", "heslo1234", false));
        await service.SetActiveAsync(jana.Id, false);

        await service.SetActiveAsync(jana.Id, true);

        Assert.True((await CheckPasswordAsync("jana@home.local", "heslo1234")).Succeeded);
        var stored = await WithUsersAsync(u => u.FindByIdAsync(jana.Id));
        Assert.True(stored!.IsActive);
        Assert.Null(stored.LockoutEnd);
    }

    [Fact]
    public async Task Deactivate_KeepsTheUserAndTheirHistory()
    {
        var (_, service) = await AdminAsync();
        var jana = await service.CreateUserAsync(new("Jana", "jana@home.local", "heslo1234", false));

        await service.SetActiveAsync(jana.Id, false);

        var list = await service.GetUsersAsync();
        Assert.False(list.Single(u => u.Id == jana.Id).IsActive); // still listed, nothing was deleted
    }

    [Fact]
    public async Task Deactivate_RefusesYourself()
    {
        var (admin, service) = await AdminAsync();
        await service.CreateUserAsync(new("Petr", "petr@home.local", "heslo1234", IsAdmin: true));

        await AssertRefusedAsync(() => service.SetActiveAsync(admin.Id, false), "sami sebe");
    }

    [Fact]
    public async Task Deactivate_CanDeactivateAnotherAdmin_WhenYouRemain()
    {
        var (_, service) = await AdminAsync();
        var petr = await service.CreateUserAsync(new("Petr", "petr@home.local", "heslo1234", IsAdmin: true));

        await service.SetActiveAsync(petr.Id, false);

        Assert.False((await service.GetUsersAsync()).Single(u => u.Id == petr.Id).IsActive);
    }

    [Fact]
    public async Task TheOnlyAdmin_CanNeitherBeDeactivatedNorDemoted()
    {
        var (admin, service) = await AdminAsync();

        await AssertRefusedAsync(() => service.SetActiveAsync(admin.Id, false), "sami sebe");
        await AssertRefusedAsync(
            () => service.UpdateUserAsync(new(admin.Id, "Jana", "admin@home.local", IsAdmin: false)),
            "sami sobě");

        var stored = await WithUsersAsync(u => u.FindByIdAsync(admin.Id));
        Assert.True(stored!.IsActive);
        Assert.True(await WithUsersAsync(u => u.IsInRoleAsync(stored, AppRoles.Admin)));
    }

    [Fact]
    public async Task SetActive_TwiceToTheSameState_ChangesNothing()
    {
        var (_, service) = await AdminAsync();
        var jana = await service.CreateUserAsync(new("Jana", "jana@home.local", "heslo1234", false));
        var stampBefore = (await WithUsersAsync(u => u.FindByIdAsync(jana.Id)))!.SecurityStamp;

        await service.SetActiveAsync(jana.Id, true); // already active

        Assert.Equal(stampBefore, (await WithUsersAsync(u => u.FindByIdAsync(jana.Id)))!.SecurityStamp);
    }

    // ---- sessions (a cookie is revalidated against the security stamp) ----

    private async Task<System.Security.Claims.ClaimsPrincipal> SessionOfAsync(string userId)
    {
        await using var scope = _host.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var signIn = scope.ServiceProvider.GetRequiredService<SignInManager<ApplicationUser>>();
        return await signIn.CreateUserPrincipalAsync((await users.FindByIdAsync(userId))!);
    }

    private async Task<bool> SessionIsStillValidAsync(System.Security.Claims.ClaimsPrincipal session)
    {
        await using var scope = _host.CreateScope();
        var signIn = scope.ServiceProvider.GetRequiredService<SignInManager<ApplicationUser>>();
        return await signIn.ValidateSecurityStampAsync(session) is not null;
    }
}
