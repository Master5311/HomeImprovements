using HomeImprovements.Tests.Infrastructure;
using HomeImprovements.Web.Data;
using HomeImprovements.Web.Services;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Caching.Memory;

namespace HomeImprovements.Tests.Services;

public class SettingsServiceTests : IDisposable
{
    private readonly IdentityTestHost _host = new();
    private readonly MemoryCache _cache = new(new MemoryCacheOptions());

    public void Dispose()
    {
        _cache.Dispose();
        _host.Dispose();
    }

    // ---- helpers ----

    private SettingsService ServiceActingAs(string? userId, bool cookieSaysAdmin = true)
    {
        var user = userId is null ? null : new CurrentUser(userId, "Test", cookieSaysAdmin);
        return new SettingsService(_host.DbFactory, new AdminGuard(new FakeCurrentUser(user)), _cache, _host.Notifier);
    }

    private async Task<SettingsService> AdminServiceAsync()
    {
        var admin = await _host.CreateUserAsync("admin@home.local", role: AppRoles.Admin);
        return ServiceActingAs(admin.Id);
    }

    private async Task<int> StoredLimitAsync()
    {
        await using var db = _host.DbFactory.CreateDbContext();
        return (await db.AppSettings.SingleAsync()).WeeklyLimitStoryPoints;
    }

    private async Task DeleteSettingsRowAsync()
    {
        await using var db = _host.DbFactory.CreateDbContext();
        db.AppSettings.RemoveRange(db.AppSettings);
        await db.SaveChangesAsync();
    }

    // ---- reading ----

    [Fact]
    public async Task OnAFreshDatabase_TheLimitIs20_InThePragueTimeZone()
    {
        var settings = await ServiceActingAs(null).GetAsync();

        Assert.Equal(20, settings.WeeklyLimitStoryPoints);
        Assert.Equal("Europe/Prague", settings.TimeZoneId);
    }

    [Fact]
    public async Task Reading_IsCached()
    {
        var service = ServiceActingAs(null);
        await service.GetAsync();

        // Changed behind the service's back: the cached value is still served.
        await using (var db = _host.DbFactory.CreateDbContext())
        {
            (await db.AppSettings.SingleAsync()).WeeklyLimitStoryPoints = 77;
            await db.SaveChangesAsync();
        }

        Assert.Equal(20, (await service.GetAsync()).WeeklyLimitStoryPoints);
    }

    [Fact]
    public async Task AMissingRow_IsCreatedWithTheDefaults()
    {
        await DeleteSettingsRowAsync();

        var settings = await ServiceActingAs(null).GetAsync();

        Assert.Equal(new AppSettingsInfo(20, "Europe/Prague"), settings);
        Assert.Equal(20, await StoredLimitAsync());
    }

    // ---- updating ----

    [Fact]
    public async Task Update_SavesTheLimit_AndReturnsIt()
    {
        var service = await AdminServiceAsync();

        var saved = await service.UpdateWeeklyLimitAsync(25);

        Assert.Equal(25, saved.WeeklyLimitStoryPoints);
        Assert.Equal(25, await StoredLimitAsync());
    }

    [Fact]
    public async Task Update_DropsTheCache_SoEveryoneSeesTheNewLimitRightAway()
    {
        var service = await AdminServiceAsync();
        Assert.Equal(20, (await service.GetAsync()).WeeklyLimitStoryPoints); // fills the cache

        await service.UpdateWeeklyLimitAsync(25);

        Assert.Equal(25, (await service.GetAsync()).WeeklyLimitStoryPoints);
        Assert.Equal(25, (await ServiceActingAs(null).GetAsync()).WeeklyLimitStoryPoints); // another request, same cache
    }

    [Theory]
    [InlineData(1)]
    [InlineData(20)]
    [InlineData(1000)]
    public async Task Update_AcceptsTheWholeRange(int limit)
    {
        var service = await AdminServiceAsync();

        Assert.Equal(limit, (await service.UpdateWeeklyLimitAsync(limit)).WeeklyLimitStoryPoints);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(-20)]
    [InlineData(1001)]
    [InlineData(int.MaxValue)]
    public async Task Update_RefusesAnInvalidLimit_InCzech_AndKeepsTheOldOne(int limit)
    {
        var service = await AdminServiceAsync();
        await service.UpdateWeeklyLimitAsync(30);

        var ex = await Assert.ThrowsAsync<DomainException>(() => service.UpdateWeeklyLimitAsync(limit));

        Assert.Equal("Týdenní limit musí být celé číslo od 1 do 1000.", ex.Message);
        Assert.Equal(30, await StoredLimitAsync());
        Assert.Equal(30, (await service.GetAsync()).WeeklyLimitStoryPoints);
    }

    [Fact]
    public async Task Update_DoesNotTouchTheTimeZone()
    {
        var service = await AdminServiceAsync();

        var saved = await service.UpdateWeeklyLimitAsync(40);

        Assert.Equal("Europe/Prague", saved.TimeZoneId);
    }

    [Fact]
    public async Task Update_CreatesTheRow_IfItWasMissing()
    {
        var service = await AdminServiceAsync();
        await DeleteSettingsRowAsync();

        await service.UpdateWeeklyLimitAsync(35);

        Assert.Equal(35, await StoredLimitAsync());
    }

    // ---- who may change it ----

    [Fact]
    public async Task AMember_MayNotChangeTheLimit_EvenWithAForgedAdminClaim()
    {
        var member = await _host.CreateUserAsync("jana@home.local");
        var service = ServiceActingAs(member.Id, cookieSaysAdmin: true);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.UpdateWeeklyLimitAsync(99));
        Assert.Equal(20, await StoredLimitAsync());
    }

    [Fact]
    public async Task SignedOut_MayNotChangeTheLimit()
    {
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => ServiceActingAs(null).UpdateWeeklyLimitAsync(99));
    }

    [Fact]
    public async Task ADeactivatedAdmin_WithAStaleCookie_MayNotChangeTheLimit()
    {
        var admin = await _host.CreateUserAsync("admin@home.local", isActive: false, role: AppRoles.Admin);
        var service = ServiceActingAs(admin.Id);

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.UpdateWeeklyLimitAsync(99));
    }

    [Fact]
    public async Task ARefusedChange_LeavesTheCacheAlone()
    {
        var member = await _host.CreateUserAsync("jana@home.local");
        var memberService = ServiceActingAs(member.Id);
        await memberService.GetAsync();

        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => memberService.UpdateWeeklyLimitAsync(99));

        Assert.Equal(20, (await memberService.GetAsync()).WeeklyLimitStoryPoints);
    }
}
