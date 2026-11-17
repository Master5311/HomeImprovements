using HomeImprovements.Tests.Infrastructure;
using HomeImprovements.Web.Data;
using HomeImprovements.Web.Services;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace HomeImprovements.Tests.Services;

public class ActivityServiceTests : IDisposable
{
    private readonly IdentityTestHost _host = new();

    public void Dispose() => _host.Dispose();

    // ---- helpers ----

    private async Task<(ApplicationUser Admin, ActivityService Service)> AdminAsync()
    {
        var admin = await _host.CreateUserAsync("admin@home.local", role: AppRoles.Admin);
        return (admin, _host.CreateActivityService(admin.Id));
    }

    private static ActivityInput Input(
        string name = "Vysávání", int points = 3, string? description = null, string? icon = "CleaningServices",
        int? sortOrder = null, bool isActive = true) => new(name, description, points, icon, sortOrder, isActive);

    private async Task<DomainException> AssertRefusedAsync(Func<Task> action, string expectedPart)
    {
        var ex = await Assert.ThrowsAsync<DomainException>(action);
        Assert.Contains(expectedPart, ex.Message);
        return ex;
    }

    /// <summary>Logs the activity as done by a user, directly in the database (the real service comes in Step 08).</summary>
    private async Task AddCompletionAsync(int activityId, int storyPoints)
    {
        var user = await _host.CreateUserAsync($"clen{Guid.NewGuid():N}@home.local");
        await using var db = _host.DbFactory.CreateDbContext();
        var now = _host.Time.GetUtcNow().UtcDateTime;
        db.ActivityCompletions.Add(new ActivityCompletion
        {
            UserId = user.Id, ActivityId = activityId, StoryPoints = storyPoints, CompletedAtUtc = now, CreatedAtUtc = now,
        });
        await db.SaveChangesAsync();
    }

    private static string[] Names(IEnumerable<ActivityListItem> items) => [.. items.Select(i => i.Name)];

    // ---- who may call ----

    [Fact]
    public async Task Member_MayOnlyReadTheActiveList()
    {
        var member = await _host.CreateUserAsync("jana@home.local");
        var (_, adminService) = await AdminAsync();
        var created = await adminService.CreateAsync(Input());
        var service = _host.CreateActivityService(member.Id, cookieSaysAdmin: true); // even a forged "admin" claim

        Assert.Single(await service.GetActiveForSelectionAsync());

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.GetAllAsync());
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.CreateAsync(Input("Nová")));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.UpdateAsync(created.Id, Input("Jiná")));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.SetActiveAsync(created.Id, false));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.MoveAsync(created.Id, up: true, includeInactive: true));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.DeleteAsync(created.Id));
    }

    [Fact]
    public async Task SignedOut_IsNotAllowedToReadEither()
    {
        var service = _host.CreateActivityService(actingUserId: null);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.GetActiveForSelectionAsync());
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.GetAllAsync());
    }

    [Fact]
    public async Task DeactivatedUser_WithAStaleCookie_IsNotAllowedToRead()
    {
        var member = await _host.CreateUserAsync("jana@home.local", isActive: false);
        var service = _host.CreateActivityService(member.Id);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.GetActiveForSelectionAsync());
    }

    [Fact]
    public async Task DemotedAdmin_WithAStaleCookie_IsNotAllowed()
    {
        var (admin, _) = await AdminAsync();
        await using (var scope = _host.CreateScope())
        {
            var users = scope.ServiceProvider.GetRequiredService<UserManager<ApplicationUser>>();
            await users.RemoveFromRoleAsync((await users.FindByIdAsync(admin.Id))!, AppRoles.Admin);
        }

        var staleService = _host.CreateActivityService(admin.Id, cookieSaysAdmin: true);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => staleService.CreateAsync(Input()));
    }

    // ---- reading ----

    [Fact]
    public async Task Selection_HasOnlyActiveActivities_InListOrder_WithPointsAndIcon()
    {
        var (_, service) = await AdminAsync();
        await service.CreateAsync(Input("Třetí", 1, sortOrder: 30, icon: "Pets"));
        await service.CreateAsync(Input("Skrytá", 9, sortOrder: 5, isActive: false));
        await service.CreateAsync(Input("První", 5, sortOrder: 10, icon: "Iron"));
        await service.CreateAsync(Input("Druhá", 2, sortOrder: 20, icon: null));

        var options = await service.GetActiveForSelectionAsync();

        Assert.Equal(["První", "Druhá", "Třetí"], options.Select(o => o.Name));
        Assert.Equal([5, 2, 1], options.Select(o => o.StoryPoints));
        Assert.Equal(["Iron", null, "Pets"], options.Select(o => o.Icon));
    }

    [Fact]
    public async Task List_OrdersBySortOrder_ThenByNameInCzechAlphabeticalOrder()
    {
        var (_, service) = await AdminAsync();
        await service.CreateAsync(Input("Čistění", sortOrder: 10));
        await service.CreateAsync(Input("Cvičení", sortOrder: 10));   // same order: "C" before "Č"
        await service.CreateAsync(Input("Auto", sortOrder: 20));
        await service.CreateAsync(Input("Zahrada", sortOrder: 5));

        Assert.Equal(["Zahrada", "Cvičení", "Čistění", "Auto"], Names(await service.GetAllAsync()));
    }

    [Fact]
    public async Task List_CanHideInactive_AndCountsEntries()
    {
        var (_, service) = await AdminAsync();
        var vacuum = await service.CreateAsync(Input("Vysávání"));
        await service.CreateAsync(Input("Staré", isActive: false));
        await AddCompletionAsync(vacuum.Id, 3);
        await AddCompletionAsync(vacuum.Id, 3);

        var all = await service.GetAllAsync(includeInactive: true);
        var activeOnly = await service.GetAllAsync(includeInactive: false);

        Assert.Equal(2, all.Count);
        Assert.Equal(["Vysávání"], Names(activeOnly));
        Assert.Equal(2, all.Single(a => a.Name == "Vysávání").CompletionCount);
        Assert.Equal(0, all.Single(a => a.Name == "Staré").CompletionCount);
    }

    // ---- create ----

    [Fact]
    public async Task Create_StoresTheValues_Trimmed()
    {
        var (_, service) = await AdminAsync();

        var created = await service.CreateAsync(Input("  Mytí oken  ", 4, "  Včetně rámů  ", "Window", sortOrder: 50));

        Assert.Equal("Mytí oken", created.Name);
        Assert.Equal("Včetně rámů", created.Description);
        Assert.Equal(4, created.StoryPoints);
        Assert.Equal("Window", created.Icon);
        Assert.Equal(50, created.SortOrder);
        Assert.True(created.IsActive);
        Assert.Equal(0, created.CompletionCount);

        await using var db = _host.DbFactory.CreateDbContext();
        var stored = await db.Activities.SingleAsync();
        Assert.Equal("Mytí oken", stored.Name);
        Assert.Equal(_host.Time.GetUtcNow().UtcDateTime, stored.CreatedAtUtc);
    }

    [Fact]
    public async Task Create_WithoutSortOrder_GoesLast()
    {
        var (_, service) = await AdminAsync();

        var first = await service.CreateAsync(Input("A"));
        var second = await service.CreateAsync(Input("B"));
        var third = await service.CreateAsync(Input("C", sortOrder: 100));
        var fourth = await service.CreateAsync(Input("D"));

        Assert.Equal(10, first.SortOrder);
        Assert.Equal(20, second.SortOrder);
        Assert.Equal(100, third.SortOrder);
        Assert.Equal(110, fourth.SortOrder);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task Create_RequiresAName(string name)
    {
        var (_, service) = await AdminAsync();

        await AssertRefusedAsync(() => service.CreateAsync(Input(name)), "Zadejte název");
    }

    [Fact]
    public async Task Create_RefusesTooLongNameAndDescription()
    {
        var (_, service) = await AdminAsync();

        await AssertRefusedAsync(() => service.CreateAsync(Input(new string('x', 101))), "nejvýše 100 znaků");
        await AssertRefusedAsync(() => service.CreateAsync(Input(description: new string('x', 501))), "nejvýše 500 znaků");
        Assert.Empty(await service.GetAllAsync());
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(101)]
    public async Task Create_RefusesPointsOutsideOneToHundred(int points)
    {
        var (_, service) = await AdminAsync();

        await AssertRefusedAsync(() => service.CreateAsync(Input(points: points)), "od 1 do 100");
    }

    [Theory]
    [InlineData(1)]
    [InlineData(100)]
    public async Task Create_AcceptsTheLimitsOfThePointsRange(int points)
    {
        var (_, service) = await AdminAsync();

        Assert.Equal(points, (await service.CreateAsync(Input(points: points))).StoryPoints);
    }

    [Fact]
    public async Task Create_RefusesAnUnknownIcon_ButAcceptsNone()
    {
        var (_, service) = await AdminAsync();

        await AssertRefusedAsync(() => service.CreateAsync(Input(icon: "NoSuchIcon")), "Neznámá ikona");
        Assert.Null((await service.CreateAsync(Input("Bez ikony", icon: null))).Icon);
        Assert.Null((await service.CreateAsync(Input("Prázdná ikona", icon: "  "))).Icon);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(100_001)]
    public async Task Create_RefusesASortOrderOutOfRange(int sortOrder)
    {
        var (_, service) = await AdminAsync();

        await AssertRefusedAsync(() => service.CreateAsync(Input(sortOrder: sortOrder)), "Pořadí musí být");
    }

    [Theory]
    [InlineData("Vysávání")]
    [InlineData("VYSÁVÁNÍ")]
    [InlineData("  vysávání ")]
    public async Task Create_RefusesADuplicateName_IgnoringCaseAndSpaces(string name)
    {
        var (_, service) = await AdminAsync();
        await service.CreateAsync(Input("Vysávání"));

        await AssertRefusedAsync(() => service.CreateAsync(Input(name)), "už existuje");
        Assert.Single(await service.GetAllAsync());
    }

    [Fact]
    public async Task Create_TreatsADifferentAccentAsADifferentName()
    {
        var (_, service) = await AdminAsync();
        await service.CreateAsync(Input("Praní"));

        await service.CreateAsync(Input("Prani")); // allowed: not the same word

        Assert.Equal(2, (await service.GetAllAsync()).Count);
    }

    // ---- update ----

    [Fact]
    public async Task Update_ChangesAllFields()
    {
        var (_, service) = await AdminAsync();
        var created = await service.CreateAsync(Input("Vysávání", 3, "Obývák", "CleaningServices", 10));

        var updated = await service.UpdateAsync(created.Id, Input("Luxování", 5, null, "Pets", 40, isActive: false));

        Assert.Equal(("Luxování", null, 5, "Pets", 40, false), (updated.Name, updated.Description, updated.StoryPoints, updated.Icon, updated.SortOrder, updated.IsActive));
        var stored = Assert.Single(await service.GetAllAsync());
        Assert.Equal("Luxování", stored.Name);
    }

    [Fact]
    public async Task Update_WithoutSortOrder_KeepsTheOldOne()
    {
        var (_, service) = await AdminAsync();
        var created = await service.CreateAsync(Input(sortOrder: 70));

        var updated = await service.UpdateAsync(created.Id, Input("Přejmenováno", sortOrder: null));

        Assert.Equal(70, updated.SortOrder);
    }

    [Fact]
    public async Task Update_MayKeepItsOwnName_EvenChangingOnlyTheCase()
    {
        var (_, service) = await AdminAsync();
        var created = await service.CreateAsync(Input("Vysávání"));

        var updated = await service.UpdateAsync(created.Id, Input("VYSÁVÁNÍ", 4));

        Assert.Equal("VYSÁVÁNÍ", updated.Name);
    }

    [Fact]
    public async Task Update_RefusesANameThatAnotherActivityHas()
    {
        var (_, service) = await AdminAsync();
        await service.CreateAsync(Input("Vysávání"));
        var other = await service.CreateAsync(Input("Žehlení"));

        await AssertRefusedAsync(() => service.UpdateAsync(other.Id, Input("vysávání")), "už existuje");
    }

    [Fact]
    public async Task Update_UnknownActivity_IsRefused()
    {
        var (_, service) = await AdminAsync();

        await AssertRefusedAsync(() => service.UpdateAsync(12345, Input()), "nebyla nalezena");
    }

    [Fact]
    public async Task Update_ChangingThePoints_DoesNotChangeEntriesAlreadyLogged()
    {
        var (_, service) = await AdminAsync();
        var created = await service.CreateAsync(Input("Vysávání", points: 3));
        await AddCompletionAsync(created.Id, storyPoints: 3);
        await AddCompletionAsync(created.Id, storyPoints: 3);

        await service.UpdateAsync(created.Id, Input("Vysávání", points: 8));

        await using var db = _host.DbFactory.CreateDbContext();
        Assert.All(await db.ActivityCompletions.ToListAsync(), c => Assert.Equal(3, c.StoryPoints));
        Assert.Equal(6, await db.ActivityCompletions.SumAsync(c => c.StoryPoints)); // the weekly totals stay as they were
        Assert.Equal(8, (await service.GetActiveForSelectionAsync()).Single().StoryPoints); // new entries use the new value
    }

    // ---- active / inactive ----

    [Fact]
    public async Task Deactivate_HidesItFromTheSelection_AndActivateBringsItBack()
    {
        var (_, service) = await AdminAsync();
        var created = await service.CreateAsync(Input());

        await service.SetActiveAsync(created.Id, false);
        Assert.Empty(await service.GetActiveForSelectionAsync());
        Assert.False(Assert.Single(await service.GetAllAsync()).IsActive);

        await service.SetActiveAsync(created.Id, true);
        Assert.Single(await service.GetActiveForSelectionAsync());
    }

    [Fact]
    public async Task SetActive_UnknownActivity_IsRefused()
    {
        var (_, service) = await AdminAsync();

        await AssertRefusedAsync(() => service.SetActiveAsync(999, false), "nebyla nalezena");
    }

    // ---- moving ----

    [Fact]
    public async Task Move_SwapsWithTheNeighbour_AndRenumbers()
    {
        var (_, service) = await AdminAsync();
        await service.CreateAsync(Input("A", sortOrder: 7));
        var b = await service.CreateAsync(Input("B", sortOrder: 8));
        await service.CreateAsync(Input("C", sortOrder: 90));

        await service.MoveAsync(b.Id, up: true, includeInactive: true);

        var list = await service.GetAllAsync();
        Assert.Equal(["B", "A", "C"], Names(list));
        Assert.Equal([10, 20, 30], list.Select(i => i.SortOrder));

        await service.MoveAsync(b.Id, up: false, includeInactive: true);
        Assert.Equal(["A", "B", "C"], Names(await service.GetAllAsync()));
    }

    [Fact]
    public async Task Move_ActivitiesWithTheSameSortOrder_StillChangesPlace()
    {
        var (_, service) = await AdminAsync();
        await service.CreateAsync(Input("Alfa", sortOrder: 0));
        var beta = await service.CreateAsync(Input("Beta", sortOrder: 0));

        await service.MoveAsync(beta.Id, up: true, includeInactive: true);

        Assert.Equal(["Beta", "Alfa"], Names(await service.GetAllAsync()));
    }

    [Fact]
    public async Task Move_FirstUpAndLastDown_ChangeNothing()
    {
        var (_, service) = await AdminAsync();
        var a = await service.CreateAsync(Input("A"));
        var b = await service.CreateAsync(Input("B"));

        await service.MoveAsync(a.Id, up: true, includeInactive: true);
        await service.MoveAsync(b.Id, up: false, includeInactive: true);

        Assert.Equal(["A", "B"], Names(await service.GetAllAsync()));
    }

    [Fact]
    public async Task Move_SkipsHiddenInactiveNeighbours_WhenTheyAreNotShown()
    {
        var (_, service) = await AdminAsync();
        var a = await service.CreateAsync(Input("A"));
        await service.CreateAsync(Input("Skrytá", isActive: false));
        var c = await service.CreateAsync(Input("C"));

        // The admin sees A, C. Moving C up has to put it before A, not just before the hidden one.
        await service.MoveAsync(c.Id, up: true, includeInactive: false);

        var visible = await service.GetAllAsync(includeInactive: false);
        Assert.Equal(["C", "A"], Names(visible));
        Assert.Equal(3, (await service.GetAllAsync()).Count); // the hidden one is still there
    }

    [Fact]
    public async Task Move_UnknownActivity_IsRefused()
    {
        var (_, service) = await AdminAsync();

        await AssertRefusedAsync(() => service.MoveAsync(999, up: true, includeInactive: true), "nebyla nalezena");
    }

    [Fact]
    public async Task Move_AffectsTheDropdownOrder()
    {
        var (_, service) = await AdminAsync();
        await service.CreateAsync(Input("A"));
        var b = await service.CreateAsync(Input("B"));

        await service.MoveAsync(b.Id, up: true, includeInactive: true);

        Assert.Equal(["B", "A"], (await service.GetActiveForSelectionAsync()).Select(o => o.Name));
    }

    // ---- delete ----

    [Fact]
    public async Task Delete_RemovesAnActivityWithoutEntries()
    {
        var (_, service) = await AdminAsync();
        var created = await service.CreateAsync(Input());

        await service.DeleteAsync(created.Id);

        Assert.Empty(await service.GetAllAsync());
    }

    [Fact]
    public async Task Delete_IsRefused_WhenThereAreEntries_AndOffersDeactivation()
    {
        var (_, service) = await AdminAsync();
        var created = await service.CreateAsync(Input("Vysávání"));
        await AddCompletionAsync(created.Id, 3);

        var ex = await AssertRefusedAsync(() => service.DeleteAsync(created.Id), "nelze smazat");

        Assert.Contains("Deaktivujte", ex.Message);
        Assert.Contains("Vysávání", ex.Message);
        Assert.Contains("(1)", ex.Message);
        Assert.Single(await service.GetAllAsync()); // still there, with its history
    }

    [Fact]
    public async Task Delete_UnknownActivity_IsRefused()
    {
        var (_, service) = await AdminAsync();

        await AssertRefusedAsync(() => service.DeleteAsync(999), "nebyla nalezena");
    }
}
