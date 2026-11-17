using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace HomeImprovements.Web.Data;

/// <summary>
/// Startup seeding: starter activities, the Admin role and the first admin account.
/// </summary>
public static class DbSeeder
{
    /// <summary>Czech starter activities (name, story points, icon key). The admin can edit them later.</summary>
    public static readonly IReadOnlyList<(string Name, int StoryPoints, string Icon)> StarterActivities =
    [
        ("Vysávání", 3, "CleaningServices"),
        ("Mytí nádobí", 2, "Kitchen"),
        ("Vynesení odpadků", 1, "DeleteOutline"),
        ("Praní prádla", 3, "LocalLaundryService"),
        ("Žehlení", 4, "Iron"),
        ("Vaření", 5, "SoupKitchen"),
        ("Úklid koupelny", 5, "Bathtub"),
        ("Nákup", 3, "ShoppingCart"),
        ("Sekání trávy", 5, "Grass"),
        ("Venčení psa", 2, "Pets"),
    ];

    /// <summary>
    /// Inserts the starter activities only when the table is empty (first run),
    /// so activities the admin deletes or renames are never re-created.
    /// </summary>
    public static async Task SeedStarterActivitiesAsync(ApplicationDbContext db, TimeProvider time, CancellationToken ct = default)
    {
        if (await db.Activities.AnyAsync(ct))
        {
            return;
        }

        var now = time.GetUtcNow().UtcDateTime;
        db.Activities.AddRange(StarterActivities.Select((a, index) => new Activity
        {
            Name = a.Name,
            StoryPoints = a.StoryPoints,
            Icon = a.Icon,
            SortOrder = (index + 1) * 10,
            CreatedAtUtc = now,
        }));

        await db.SaveChangesAsync(ct);
    }

    /// <summary>Applies pending migrations (Development only) and runs the seeders.</summary>
    public static async Task InitializeDatabaseAsync(this WebApplication app)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var services = scope.ServiceProvider;
        var db = services.GetRequiredService<ApplicationDbContext>();

        if (app.Environment.IsDevelopment())
        {
            await db.Database.MigrateAsync();
        }

        var time = services.GetRequiredService<TimeProvider>();
        await SeedStarterActivitiesAsync(db, time);

        await AdminSeeder.SeedAsync(
            services.GetRequiredService<UserManager<ApplicationUser>>(),
            services.GetRequiredService<RoleManager<IdentityRole>>(),
            app.Configuration,
            time,
            services.GetRequiredService<ILoggerFactory>().CreateLogger(nameof(AdminSeeder)));
    }
}
