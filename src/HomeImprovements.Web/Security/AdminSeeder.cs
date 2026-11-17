using Microsoft.AspNetCore.Identity;

namespace HomeImprovements.Web.Security;

/// <summary>
/// Creates the Admin role and, when no admin exists yet, the first admin account from configuration
/// (<c>Seed:AdminEmail</c>, <c>Seed:AdminDisplayName</c>, <c>Seed:AdminPassword</c>).
/// The password comes from User Secrets or an environment variable, never from appsettings.json.
/// </summary>
public static class AdminSeeder
{
    public static async Task SeedAsync(
        UserManager<ApplicationUser> users,
        RoleManager<IdentityRole> roles,
        IConfiguration configuration,
        TimeProvider time,
        ILogger logger)
    {
        if (!await roles.RoleExistsAsync(AppRoles.Admin))
        {
            var created = await roles.CreateAsync(new IdentityRole(AppRoles.Admin));
            if (!created.Succeeded)
            {
                throw new InvalidOperationException(
                    $"Nepodařilo se vytvořit roli {AppRoles.Admin}: {Describe(created)}");
            }
        }

        if ((await users.GetUsersInRoleAsync(AppRoles.Admin)).Count > 0)
        {
            return;
        }

        var email = configuration["Seed:AdminEmail"];
        var displayName = configuration["Seed:AdminDisplayName"];
        var password = configuration["Seed:AdminPassword"];

        if (string.IsNullOrWhiteSpace(email) || string.IsNullOrEmpty(password))
        {
            logger.LogWarning(
                "No administrator exists and Seed:AdminEmail / Seed:AdminPassword are not configured. " +
                "Set the password with: dotnet user-secrets set \"Seed:AdminPassword\" \"<password>\"");
            return;
        }

        var admin = await users.FindByEmailAsync(email);
        if (admin is null)
        {
            admin = new ApplicationUser
            {
                UserName = email,
                Email = email,
                EmailConfirmed = true,
                DisplayName = string.IsNullOrWhiteSpace(displayName) ? "Administrátor" : displayName.Trim(),
                IsActive = true,
                CreatedAtUtc = time.GetUtcNow().UtcDateTime,
            };

            var result = await users.CreateAsync(admin, password);
            if (!result.Succeeded)
            {
                logger.LogError("The administrator account could not be created: {Errors}", Describe(result));
                return;
            }
        }

        var inRole = await users.AddToRoleAsync(admin, AppRoles.Admin);
        if (!inRole.Succeeded)
        {
            logger.LogError("The administrator role could not be assigned: {Errors}", Describe(inRole));
            return;
        }

        logger.LogInformation("Administrator account {Email} is ready.", email);
    }

    private static string Describe(IdentityResult result) => string.Join(" ", result.Errors.Select(e => e.Description));
}
