using HomeImprovements.Tests.Infrastructure;
using HomeImprovements.Web.Data;
using HomeImprovements.Web.Security;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace HomeImprovements.Tests.Security;

public class AdminSeederTests : IDisposable
{
    private readonly IdentityTestHost _host = new();

    public void Dispose() => _host.Dispose();

    private static IConfiguration Config(string? email = "admin@home.local", string? name = "Správce", string? password = "heslo1234") =>
        new ConfigurationBuilder()
            .AddInMemoryCollection(new Dictionary<string, string?>
            {
                ["Seed:AdminEmail"] = email,
                ["Seed:AdminDisplayName"] = name,
                ["Seed:AdminPassword"] = password,
            })
            .Build();

    private async Task SeedAsync(IConfiguration configuration)
    {
        await using var scope = _host.CreateScope();
        await AdminSeeder.SeedAsync(
            scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>(),
            scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>(),
            configuration,
            _host.Time,
            _host.CreateLogger());
    }

    private async Task<List<ApplicationUser>> GetAdminsAsync()
    {
        await using var scope = _host.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        return [.. await users.GetUsersInRoleAsync(AppRoles.Admin)];
    }

    [Fact]
    public async Task CreatesAdminRoleAndFirstAdmin()
    {
        await SeedAsync(Config());

        var admin = Assert.Single(await GetAdminsAsync());
        Assert.Equal("admin@home.local", admin.Email);
        Assert.Equal("admin@home.local", admin.UserName);
        Assert.Equal("Správce", admin.DisplayName);
        Assert.True(admin.IsActive);
        Assert.Equal(_host.Time.GetUtcNow().UtcDateTime, admin.CreatedAtUtc);

        await using var scope = _host.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        Assert.True(await users.CheckPasswordAsync(admin, "heslo1234"));
    }

    [Fact]
    public async Task RunningTwice_DoesNotCreateAnotherAdmin()
    {
        await SeedAsync(Config());
        await SeedAsync(Config(email: "jiny@home.local"));

        Assert.Single(await GetAdminsAsync());
    }

    [Fact]
    public async Task WhenAnAdminAlreadyExists_NothingIsCreated()
    {
        await _host.CreateUserAsync("existing@home.local", role: AppRoles.Admin);

        await SeedAsync(Config());

        var admin = Assert.Single(await GetAdminsAsync());
        Assert.Equal("existing@home.local", admin.Email);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    public async Task WithoutPassword_OnlyTheRoleIsCreated(string? password)
    {
        await SeedAsync(Config(password: password));

        Assert.Empty(await GetAdminsAsync());
        await using var scope = _host.CreateScope();
        Assert.True(await scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole>>().RoleExistsAsync(AppRoles.Admin));
    }

    [Fact]
    public async Task WeakPassword_DoesNotCreateAdminAndDoesNotThrow()
    {
        await SeedAsync(Config(password: "abc"));

        Assert.Empty(await GetAdminsAsync());
    }

    [Fact]
    public async Task ExistingNonAdminUserWithTheConfiguredEmail_IsPromoted()
    {
        await _host.CreateUserAsync("admin@home.local");

        await SeedAsync(Config());

        var admin = Assert.Single(await GetAdminsAsync());
        Assert.Equal("admin@home.local", admin.Email);
        await using var scope = _host.CreateScope();
        Assert.Equal(1, await scope.ServiceProvider.GetRequiredService<ApplicationDbContext>().Users.CountAsync());
    }
}
