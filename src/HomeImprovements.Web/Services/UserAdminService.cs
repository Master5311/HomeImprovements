using System.ComponentModel.DataAnnotations;
using System.Globalization;
using HomeImprovements.Web.Data;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace HomeImprovements.Web.Services;

public sealed record UserListItem(
    string Id,
    string DisplayName,
    string Email,
    bool IsActive,
    bool IsAdmin,
    DateTime CreatedAtUtc,
    DateTime? LastCompletionUtc);

public sealed record CreateUserRequest(string DisplayName, string Email, string Password, bool IsAdmin);

public sealed record UpdateUserRequest(string Id, string DisplayName, string Email, bool IsAdmin);

/// <summary>
/// Family member accounts, for administrators. Every method checks, against the database, that the caller
/// is an active admin (a stale cookie of a demoted admin is not enough). Users are never deleted, so their
/// history is kept: deactivation is the "delete".
/// </summary>
public sealed class UserAdminService(
    IServiceScopeFactory scopeFactory,
    ICurrentUserService currentUser,
    TimeProvider time,
    OverviewNotifier notifier)
{
    private static readonly EmailAddressAttribute EmailValidator = new();

    public async Task<IReadOnlyList<UserListItem>> GetUsersAsync(CancellationToken ct = default)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        await RequireAdminAsync(users);

        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        var adminRoleId = await db.Roles
            .Where(r => r.Name == AppRoles.Admin)
            .Select(r => r.Id)
            .FirstOrDefaultAsync(ct);

        var items = await db.Users
            .AsNoTracking()
            .Select(u => new UserListItem(
                u.Id,
                u.DisplayName,
                u.Email ?? string.Empty,
                u.IsActive,
                db.UserRoles.Any(ur => ur.UserId == u.Id && ur.RoleId == adminRoleId),
                u.CreatedAtUtc,
                db.ActivityCompletions.Where(c => c.UserId == u.Id).Max(c => (DateTime?)c.CompletedAtUtc)))
            .ToListAsync(ct);

        // Czech alphabetical order (so "Čech" comes after "Cyril"), which SQL Server's collation may not match.
        var czech = CultureInfo.GetCultureInfo("cs-CZ").CompareInfo;
        items.Sort((a, b) => czech.Compare(a.DisplayName, b.DisplayName, CompareOptions.IgnoreCase));
        return items;
    }

    public async Task<UserListItem> CreateUserAsync(CreateUserRequest request)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        await RequireAdminAsync(users);

        var displayName = ValidateDisplayName(request.DisplayName);
        var email = ValidateEmail(request.Email);
        await EnsureEmailIsFreeAsync(users, email, exceptUserId: null);

        var user = new ApplicationUser
        {
            UserName = email,
            Email = email,
            EmailConfirmed = true, // the admin vouches for the address, there is no confirmation mail
            DisplayName = displayName,
            IsActive = true,
            CreatedAtUtc = time.GetUtcNow().UtcDateTime,
        };

        Check(await users.CreateAsync(user, request.Password ?? string.Empty));

        if (request.IsAdmin)
        {
            var inRole = await users.AddToRoleAsync(user, AppRoles.Admin);
            if (!inRole.Succeeded)
            {
                await users.DeleteAsync(user); // never leave a half-created account behind
                Check(inRole);
            }
        }

        notifier.NotifyChanged(); // a new member appears in the overview
        return ToItem(user, request.IsAdmin, lastCompletionUtc: null);
    }

    public async Task<UserListItem> UpdateUserAsync(UpdateUserRequest request)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var admin = await RequireAdminAsync(users);

        var target = await FindAsync(users, request.Id);
        var displayName = ValidateDisplayName(request.DisplayName);
        var email = ValidateEmail(request.Email);

        var wasAdmin = await users.IsInRoleAsync(target, AppRoles.Admin);
        if (wasAdmin && !request.IsAdmin)
        {
            if (target.Id == admin.Id)
            {
                throw new DomainException("Nemůžete odebrat roli správce sami sobě.");
            }

            await EnsureAnotherActiveAdminAsync(users, target.Id);
        }

        if (!string.Equals(email, target.Email, StringComparison.OrdinalIgnoreCase))
        {
            await EnsureEmailIsFreeAsync(users, email, exceptUserId: target.Id);
            Check(await users.SetEmailAsync(target, email));
            Check(await users.SetUserNameAsync(target, email)); // the e-mail is the sign-in name
        }

        target.DisplayName = displayName;
        target.EmailConfirmed = true; // SetEmailAsync resets it
        Check(await users.UpdateAsync(target));

        if (wasAdmin != request.IsAdmin)
        {
            Check(request.IsAdmin
                ? await users.AddToRoleAsync(target, AppRoles.Admin)
                : await users.RemoveFromRoleAsync(target, AppRoles.Admin));

            // Roles travel in the sign-in cookie. A new stamp ends the old sessions, so the next sign-in has the new role.
            Check(await users.UpdateSecurityStampAsync(target));
        }

        notifier.NotifyChanged(); // the overview shows the display name
        return ToItem(target, request.IsAdmin, lastCompletionUtc: await LastCompletionAsync(scope, target.Id));
    }

    /// <summary>Sets a new password. A locked-out (but active) user is unlocked too, and open sessions end.</summary>
    public async Task ResetPasswordAsync(string userId, string newPassword)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        await RequireAdminAsync(users);

        var target = await FindAsync(users, userId);

        var token = await users.GeneratePasswordResetTokenAsync(target);
        Check(await users.ResetPasswordAsync(target, token, newPassword ?? string.Empty));

        if (target.IsActive)
        {
            Check(await users.SetLockoutEndDateAsync(target, null));
            Check(await users.ResetAccessFailedCountAsync(target));
        }
    }

    public async Task SetActiveAsync(string userId, bool isActive)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
        var admin = await RequireAdminAsync(users);

        var target = await FindAsync(users, userId);
        if (target.IsActive == isActive)
        {
            return;
        }

        if (!isActive)
        {
            if (target.Id == admin.Id)
            {
                throw new DomainException("Nemůžete deaktivovat sami sebe.");
            }

            if (await users.IsInRoleAsync(target, AppRoles.Admin))
            {
                await EnsureAnotherActiveAdminAsync(users, target.Id);
            }
        }

        target.IsActive = isActive;
        Check(await users.UpdateAsync(target));

        if (isActive)
        {
            Check(await users.SetLockoutEndDateAsync(target, null));
            Check(await users.ResetAccessFailedCountAsync(target));
        }
        else
        {
            // Belt and braces next to the IsActive check at sign-in.
            Check(await users.SetLockoutEnabledAsync(target, true));
            Check(await users.SetLockoutEndDateAsync(target, DateTimeOffset.MaxValue));
        }

        // Ends open sessions (they are revalidated about once a minute).
        Check(await users.UpdateSecurityStampAsync(target));

        notifier.NotifyChanged(); // a deactivated member leaves the overview, an activated one returns
    }

    // ---- helpers ----

    /// <summary>The caller must be an active admin <i>in the database</i>, not just according to the cookie.</summary>
    private async Task<ApplicationUser> RequireAdminAsync(UserManager<ApplicationUser> users)
    {
        var me = await currentUser.GetAsync();
        var user = me is null ? null : await users.FindByIdAsync(me.UserId);

        if (user is null || !user.IsActive || !await users.IsInRoleAsync(user, AppRoles.Admin))
        {
            throw new UnauthorizedAccessException("Tuto operaci smí provést jen správce.");
        }

        return user;
    }

    private static async Task<ApplicationUser> FindAsync(UserManager<ApplicationUser> users, string? userId)
        => (string.IsNullOrEmpty(userId) ? null : await users.FindByIdAsync(userId))
           ?? throw new DomainException("Uživatel nebyl nalezen.");

    private static async Task EnsureAnotherActiveAdminAsync(UserManager<ApplicationUser> users, string exceptUserId)
    {
        var admins = await users.GetUsersInRoleAsync(AppRoles.Admin);
        if (!admins.Any(a => a.IsActive && a.Id != exceptUserId))
        {
            throw new DomainException("V aplikaci musí zůstat alespoň jeden aktivní správce.");
        }
    }

    private static async Task EnsureEmailIsFreeAsync(UserManager<ApplicationUser> users, string email, string? exceptUserId)
    {
        var existing = await users.FindByEmailAsync(email);
        if (existing is not null && existing.Id != exceptUserId)
        {
            throw new DomainException($"E-mail „{email}“ už používá jiný uživatel.");
        }
    }

    private static string ValidateDisplayName(string? displayName)
    {
        var name = displayName?.Trim() ?? string.Empty;
        if (name.Length == 0)
        {
            throw new DomainException("Zadejte jméno.");
        }

        if (name.Length > ApplicationUser.DisplayNameMaxLength)
        {
            throw new DomainException($"Jméno může mít nejvýše {ApplicationUser.DisplayNameMaxLength} znaků.");
        }

        return name;
    }

    private static string ValidateEmail(string? email)
    {
        var value = email?.Trim() ?? string.Empty;
        if (value.Length == 0 || !EmailValidator.IsValid(value))
        {
            throw new DomainException("Zadejte platný e-mail.");
        }

        return value;
    }

    /// <summary>Turns a failed Identity result into a Czech <see cref="DomainException"/>.</summary>
    private static void Check(IdentityResult result)
    {
        if (!result.Succeeded)
        {
            throw new DomainException(string.Join(" ", result.Errors.Select(e => e.Description).Distinct()));
        }
    }

    private static async Task<DateTime?> LastCompletionAsync(AsyncServiceScope scope, string userId)
    {
        var db = scope.ServiceProvider.GetRequiredService<ApplicationDbContext>();
        return await db.ActivityCompletions
            .Where(c => c.UserId == userId)
            .MaxAsync(c => (DateTime?)c.CompletedAtUtc);
    }

    private static UserListItem ToItem(ApplicationUser user, bool isAdmin, DateTime? lastCompletionUtc) => new(
        user.Id, user.DisplayName, user.Email ?? string.Empty, user.IsActive, isAdmin, user.CreatedAtUtc, lastCompletionUtc);
}
