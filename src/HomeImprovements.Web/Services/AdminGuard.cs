using HomeImprovements.Web.Data;
using Microsoft.EntityFrameworkCore;

namespace HomeImprovements.Web.Services;

/// <summary>
/// Who may call a service method. The answer comes from the database, not from the sign-in cookie,
/// so a deactivated user or a demoted admin with an old cookie is refused immediately.
/// </summary>
public sealed class AdminGuard(ICurrentUserService currentUser)
{
    /// <summary>Any signed-in, active user. Returns the user's id.</summary>
    public async Task<string> RequireActiveUserAsync(ApplicationDbContext db, CancellationToken ct = default)
    {
        var me = await currentUser.GetAsync() ?? throw new UnauthorizedAccessException("Nejste přihlášen.");

        var isActive = await db.Users.AnyAsync(u => u.Id == me.UserId && u.IsActive, ct);
        if (!isActive)
        {
            throw new UnauthorizedAccessException("Váš účet není aktivní.");
        }

        return me.UserId;
    }

    /// <summary>An active user who is an admin. Returns the user's id.</summary>
    public async Task<string> RequireAdminAsync(ApplicationDbContext db, CancellationToken ct = default)
    {
        var userId = await RequireActiveUserAsync(db, ct);

        if (!await IsAdminAsync(db, userId, ct))
        {
            throw new UnauthorizedAccessException("Tuto operaci smí provést jen správce.");
        }

        return userId;
    }

    /// <summary>Whether the user has the admin role (from the database). For checks that must not throw.</summary>
    public static Task<bool> IsAdminAsync(ApplicationDbContext db, string userId, CancellationToken ct = default) =>
        (from userRole in db.UserRoles
         join role in db.Roles on userRole.RoleId equals role.Id
         where userRole.UserId == userId && role.Name == AppRoles.Admin
         select userRole).AnyAsync(ct);
}
