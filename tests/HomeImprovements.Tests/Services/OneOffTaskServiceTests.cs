using HomeImprovements.Tests.Infrastructure;
using HomeImprovements.Web.Data;
using HomeImprovements.Web.Services;
using Microsoft.EntityFrameworkCore;

namespace HomeImprovements.Tests.Services;

public class OneOffTaskServiceTests : IDisposable
{
    private readonly IdentityTestHost _host = new();

    public void Dispose() => _host.Dispose();

    private async Task<(OneOffTaskService Service, string AdminId)> AdminAsync()
    {
        var admin = await _host.CreateUserAsync("admin@home.local", displayName: "Správce", role: AppRoles.Admin);
        return (_host.CreateOneOffTaskService(admin.Id), admin.Id);
    }

    [Fact]
    public async Task AnyMember_CanSetATask_ButOnlyAnAdminListsEditsAndDeletes()
    {
        var jana = await _host.CreateUserAsync("jana@home.local", displayName: "Jana");
        var petr = await _host.CreateUserAsync("petr@home.local");
        var member = _host.CreateOneOffTaskService(jana.Id, cookieSaysAdmin: false);

        Assert.Equal(2, (await member.GetUserChoicesAsync()).Count);
        var task = await member.CreateAsync(new OneOffTaskInput(petr.Id, "Okna", null, 5, null));
        Assert.Equal("Jana", task.CreatedByName);

        var petrsOptions = await _host.CreateActivityService(petr.Id, false).GetActiveForSelectionAsync();
        Assert.Equal("Jana", petrsOptions.Single().SetBy);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => member.GetAllAsync());
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            member.UpdateAsync(task.Id, new OneOffTaskInput(petr.Id, "X", null, 1, null), task.Version));
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => member.DeleteAsync(task.Id, task.Version));
    }

    [Fact]
    public async Task NobodyIsSignedIn_CannotSetATask()
    {
        var jana = await _host.CreateUserAsync("jana@home.local");
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() =>
            _host.CreateOneOffTaskService(null).CreateAsync(new OneOffTaskInput(jana.Id, "Okna", null, 5, null)));
    }

    [Fact]
    public async Task TheTask_ShowsOnTopForItsUserOnly_OldestFirst()
    {
        var (service, _) = await AdminAsync();
        var jana = await _host.CreateUserAsync("jana@home.local");
        var petr = await _host.CreateUserAsync("petr@home.local");
        await _host.CreateActivityAsync("Vysávání", 3);

        await service.CreateAsync(new OneOffTaskInput(jana.Id, "První", "Popis", 5, null));
        _host.Time.Advance(TimeSpan.FromMinutes(5));
        await service.CreateAsync(new OneOffTaskInput(jana.Id, "Druhý", null, 2, null));
        await service.CreateAsync(new OneOffTaskInput(petr.Id, "Petrův", null, 2, null));

        var janas = await _host.CreateActivityService(jana.Id, cookieSaysAdmin: false).GetActiveForSelectionAsync();
        Assert.Equal(["První", "Druhý", "Vysávání"], janas.Select(o => o.Name));
        Assert.Equal([true, true, false], janas.Select(o => o.IsOneOff));

        var petrs = await _host.CreateActivityService(petr.Id, cookieSaysAdmin: false).GetActiveForSelectionAsync();
        Assert.Equal(["Petrův", "Vysávání"], petrs.Select(o => o.Name));
    }

    [Fact]
    public async Task CompletingTheTask_RecordsItsPoints_AndRemovesItFromTheList()
    {
        var (service, _) = await AdminAsync();
        var jana = await _host.CreateUserAsync("jana@home.local");
        var task = await service.CreateAsync(new OneOffTaskInput(jana.Id, "Okna", null, 8, null));
        var completion = _host.CreateCompletionService(jana.Id);

        var result = await completion.RecordAsync(task.Id);

        Assert.Equal(8, result.WeekPoints);
        Assert.Empty(await _host.CreateActivityService(jana.Id, false).GetActiveForSelectionAsync());
        Assert.Equal("Okna", (await completion.GetMyHistoryAsync()).Weeks.Single().Entries.Single().ActivityName);
        Assert.True((await service.GetAllAsync()).Single().IsCompleted);

        // done once: it can't be recorded twice
        await Assert.ThrowsAsync<DomainException>(() => completion.RecordAsync(task.Id));
    }

    [Fact]
    public async Task AnotherUser_CannotCompleteTheTask()
    {
        var (service, _) = await AdminAsync();
        var jana = await _host.CreateUserAsync("jana@home.local");
        var petr = await _host.CreateUserAsync("petr@home.local");
        var task = await service.CreateAsync(new OneOffTaskInput(jana.Id, "Okna", null, 8, null));

        await Assert.ThrowsAsync<DomainException>(() => _host.CreateCompletionService(petr.Id).RecordAsync(task.Id));
    }

    [Fact]
    public async Task UndoingTheCompletion_OpensTheTaskAgain()
    {
        var (service, _) = await AdminAsync();
        var jana = await _host.CreateUserAsync("jana@home.local");
        var task = await service.CreateAsync(new OneOffTaskInput(jana.Id, "Okna", null, 8, null));
        var completion = _host.CreateCompletionService(jana.Id);
        var done = await completion.RecordAsync(task.Id);

        await completion.UndoAsync(done.Completion.Id);

        Assert.Single(await _host.CreateActivityService(jana.Id, false).GetActiveForSelectionAsync());
        Assert.False((await service.GetAllAsync()).Single().IsCompleted);
    }

    [Fact]
    public async Task AnOpenTask_CanBeEditedAndDeleted_ACompletedOneCannot()
    {
        var (service, _) = await AdminAsync();
        var jana = await _host.CreateUserAsync("jana@home.local");
        var petr = await _host.CreateUserAsync("petr@home.local");
        var task = await service.CreateAsync(new OneOffTaskInput(jana.Id, "Okna", null, 8, null));

        var edited = await service.UpdateAsync(task.Id, new OneOffTaskInput(petr.Id, "Dveře", "Nový popis", 4, "CleaningServices"), task.Version);
        Assert.Equal(("Dveře", "Nový popis", 4, petr.Id), (edited.Name, edited.Description, edited.StoryPoints, edited.UserId));

        // an edit that started from an older version is refused
        await Assert.ThrowsAsync<DomainException>(() =>
            service.UpdateAsync(task.Id, new OneOffTaskInput(petr.Id, "X", null, 1, null), task.Version));

        await _host.CreateCompletionService(petr.Id).RecordAsync(task.Id);
        await Assert.ThrowsAsync<DomainException>(() => service.DeleteAsync(task.Id, edited.Version));

        var other = await service.CreateAsync(new OneOffTaskInput(jana.Id, "Jiný", null, 1, null));
        await service.DeleteAsync(other.Id, other.Version);
        Assert.Single(await service.GetAllAsync());
    }

    [Fact]
    public async Task OneOffTasks_AreNotPartOfTheRegularActivities()
    {
        var (service, adminId) = await AdminAsync();
        var jana = await _host.CreateUserAsync("jana@home.local");
        await service.CreateAsync(new OneOffTaskInput(jana.Id, "Okna", null, 8, null));

        Assert.Empty(await _host.CreateActivityService(adminId).GetAllAsync());

        // and a regular activity may take the same name
        await _host.CreateActivityService(adminId).CreateAsync(new ActivityInput("Okna", null, 3, null, null));
        await using var db = _host.DbFactory.CreateDbContext();
        Assert.Equal(2, await db.Activities.CountAsync(a => a.Name == "Okna"));
    }
}
