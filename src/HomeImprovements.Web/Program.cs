using System.Globalization;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection.Extensions;
using MudBlazor;
using MudBlazor.Services;
using HomeImprovements.Web.Components;
using HomeImprovements.Web.Components.Account;
using HomeImprovements.Web.Data;
using HomeImprovements.Web.Resources;

// The UI is Czech only (see documentation/00-overview.md).
var czechCulture = new CultureInfo("cs-CZ");
CultureInfo.DefaultThreadCurrentCulture = czechCulture;
CultureInfo.DefaultThreadCurrentUICulture = czechCulture;

var builder = WebApplication.CreateBuilder(args);

// Add services to the container.
builder.Services.AddRazorComponents()
    .AddInteractiveServerComponents();

builder.Services.AddMudServices(config =>
{
    // Bottom centre keeps the page's action buttons uncovered (on phones app.css lifts it above the bottom bar).
    config.SnackbarConfiguration.PositionClass = Defaults.Classes.Position.BottomCenter;
});
builder.Services.AddTransient<MudLocalizer, CzechMudLocalizer>();
builder.Services.AddLocalization();

builder.Services.AddCascadingAuthenticationState();
builder.Services.AddScoped<IdentityRedirectManager>();
builder.Services.AddScoped<AuthenticationStateProvider, IdentityRevalidatingAuthenticationStateProvider>();

builder.Services.AddAuthentication(options =>
    {
        options.DefaultScheme = IdentityConstants.ApplicationScheme;
        options.DefaultSignInScheme = IdentityConstants.ExternalScheme;
    })
    .AddIdentityCookies();

var connectionString = builder.Configuration.GetConnectionString("DefaultConnection") ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.");
// Services use IDbContextFactory so a long-lived Blazor circuit never shares one DbContext.
// Identity's stores still need a scoped DbContext, created from the same factory.
builder.Services.AddDbContextFactory<ApplicationDbContext>(options =>
    options.UseSqlServer(connectionString));
builder.Services.TryAddScoped(sp => sp.GetRequiredService<IDbContextFactory<ApplicationDbContext>>().CreateDbContext());
builder.Services.AddDatabaseDeveloperPageExceptionFilter();

builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddMemoryCache();
builder.Services.AddScoped<AdminGuard>();
builder.Services.AddScoped<SettingsService>();
builder.Services.AddScoped<CompletionService>();
builder.Services.AddScoped<EntryAdminService>();
builder.Services.AddSingleton<OverviewNotifier>();
builder.Services.AddScoped<OverviewService>();
builder.Services.AddScoped<UserAdminService>();
builder.Services.AddScoped<ActivityService>();
builder.Services.AddScoped<OneOffTaskService>();

builder.Services.AddHomeImprovementsIdentity();
builder.Services.AddHomeImprovementsAuthorization();

// Temporary escape hatch for running over plain HTTP (e.g. before the certificate is in place): browsers drop a
// Secure cookie received over HTTP, so nobody could sign in. Never enable this once HTTPS works.
if (builder.Configuration.GetValue<bool>("Security:AllowInsecureCookies"))
{
    builder.Services.PostConfigure<Microsoft.AspNetCore.Authentication.Cookies.CookieAuthenticationOptions>(
        IdentityConstants.ApplicationScheme,
        options => options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest);
}
builder.Services.AddLoginRateLimiting();

var app = builder.Build();

await app.InitializeDatabaseAsync();

// Configure the HTTP request pipeline.
if (app.Environment.IsDevelopment())
{
    app.UseMigrationsEndPoint();
}
else
{
    app.UseExceptionHandler("/Error", createScopeForErrors: true);
    // The default HSTS value is 30 days. You may want to change this for production scenarios, see https://aka.ms/aspnetcore-hsts.
    app.UseHsts();
}
app.UseStatusCodePagesWithReExecute("/not-found", createScopeForStatusCodePages: true);
app.UseHttpsRedirection();
app.UseHomeImprovementsSecurityHeaders();

app.UseRequestLocalization(options =>
{
    options.SetDefaultCulture(czechCulture.Name);
    options.AddSupportedCultures(czechCulture.Name);
    options.AddSupportedUICultures(czechCulture.Name);
});

app.UseRateLimiter();
app.UseAuthentication();
app.UseAuthorization();
app.UseAntiforgery();

// Everything requires a signed-in user (fallback policy), but the login page needs its CSS and scripts.
app.MapStaticAssets().AllowAnonymous();
app.MapRazorComponents<App>()
    .AddInteractiveServerRenderMode();

// Add additional endpoints required by the Identity /Account Razor components.
app.MapAdditionalIdentityEndpoints();

// The pictures of one-off tasks (shown and downloaded from the dashboard).
app.MapTaskImageEndpoints();

app.Run();
