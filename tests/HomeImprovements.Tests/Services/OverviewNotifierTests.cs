using HomeImprovements.Tests.Infrastructure;
using HomeImprovements.Web.Services;
using Microsoft.Extensions.Logging.Abstractions;

namespace HomeImprovements.Tests.Services;

public class OverviewNotifierTests : IDisposable
{
    private readonly IdentityTestHost _host = new();
    private int _changes;

    public OverviewNotifierTests() => _host.Notifier.Changed += () => _changes++;

    public void Dispose() => _host.Dispose();

    // ---- the notifier itself ----

    [Fact]
    public void EverySubscriber_IsCalled()
    {
        var notifier = new OverviewNotifier(NullLogger<OverviewNotifier>.Instance);
        int a = 0, b = 0;
        notifier.Changed += () => a++;
        notifier.Changed += () => b++;

        notifier.NotifyChanged();

        Assert.Equal((1, 1), (a, b));
    }

    [Fact]
    public void WithoutSubscribers_NothingHappens()
    {
        new OverviewNotifier(NullLogger<OverviewNotifier>.Instance).NotifyChanged();
    }

    [Fact]
    public void AFailingSubscriber_NeitherStopsTheOthers_NorTheCaller()
    {
        var notifier = new OverviewNotifier(NullLogger<OverviewNotifier>.Instance);
        var reached = 0;
        notifier.Changed += () => throw new ObjectDisposedException("a page that was just closed");
        notifier.Changed += () => reached++;

        notifier.NotifyChanged(); // must not throw

        Assert.Equal(1, reached);
    }

    [Fact]
    public void AnUnsubscribedHandler_IsNotCalledAny_More()
    {
        var notifier = new OverviewNotifier(NullLogger<OverviewNotifier>.Instance);
        var calls = 0;
        void Handler() => calls++;
        notifier.Changed += Handler;
        notifier.NotifyChanged();

        notifier.Changed -= Handler;
        notifier.NotifyChanged();

        Assert.Equal(1, calls);
    }

    // ---- what tells the overview that something changed ----

    [Fact]
    public async Task RecordingAnEntry_TellsTheOverview_OnlyWhenItSucceeds()
    {
        var user = await _host.CreateUserAsync("jana@home.local");
        var service = _host.CreateCompletionService(user.Id);
        var vacuum = await _host.CreateActivityAsync();
        var inactive = await _host.CreateActivityAsync("Stará", isActive: false);

        await Assert.ThrowsAsync<DomainException>(() => service.RecordAsync(inactive));
        Assert.Equal(0, _changes);

        await service.RecordAsync(vacuum);
        Assert.Equal(1, _changes);
    }

    [Fact]
    public async Task ChangingTheLimit_TellsTheOverview_ARefusedChangeDoesNot()
    {
        var admin = await _host.CreateUserAsync("admin@home.local", role: AppRoles.Admin);
        var settings = new SettingsService(_host.DbFactory, new AdminGuard(new FakeCurrentUser(new CurrentUser(admin.Id, "A", true))),
            new Microsoft.Extensions.Caching.Memory.MemoryCache(new Microsoft.Extensions.Caching.Memory.MemoryCacheOptions()), _host.Notifier);

        await Assert.ThrowsAsync<DomainException>(() => settings.UpdateWeeklyLimitAsync(0));
        Assert.Equal(0, _changes);

        await settings.UpdateWeeklyLimitAsync(25);
        Assert.Equal(1, _changes);
    }

    [Fact]
    public async Task CreatingEditingAndDeactivatingAMember_TellTheOverview()
    {
        var admin = await _host.CreateUserAsync("admin@home.local", role: AppRoles.Admin);
        var service = _host.CreateUserAdminService(admin.Id);

        var created = await service.CreateUserAsync(new("Ema", "ema@home.local", "heslo1234", false));
        Assert.Equal(1, _changes);

        await service.UpdateUserAsync(new(created.Id, "Ema Nová", "ema@home.local", false));
        Assert.Equal(2, _changes);

        await service.SetActiveAsync(created.Id, false);
        Assert.Equal(3, _changes);

        await service.SetActiveAsync(created.Id, false); // already inactive: nothing changed, nobody is told
        Assert.Equal(3, _changes);
    }

    [Fact]
    public async Task ARefusedUserChange_DoesNotTellTheOverview()
    {
        var admin = await _host.CreateUserAsync("admin@home.local", role: AppRoles.Admin);
        var service = _host.CreateUserAdminService(admin.Id);

        await Assert.ThrowsAsync<DomainException>(() => service.SetActiveAsync(admin.Id, false)); // yourself

        Assert.Equal(0, _changes);
    }
}
