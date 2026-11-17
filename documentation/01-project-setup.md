# Step 01 – Project Setup

## Goal
Create the solution skeleton with the agreed tech stack. When this step is done, an empty
app with a MudBlazor layout runs locally and uses Czech culture.

## Prerequisites
- .NET 10 SDK (`dotnet --version` ≥ 10.0)
- SQL Server (Developer or Express) running on `localhost` with Windows authentication
- SQL Server Management Studio or Azure Data Studio (optional, for inspecting data)
- EF Core CLI: `dotnet tool install --global dotnet-ef`
- Git
- A trusted development HTTPS certificate: `dotnet dev-certs https --trust`. The app always runs over HTTPS, so the HTTP-only launch profile is removed from `launchSettings.json`.

## Tasks

### 1.1 Repository
- `git init` in `c:\git\home-improvements`.
- Add a `.gitignore` (`dotnet new gitignore`) and `.editorconfig`.
- Add a `README.md` with a short description that links to `documentation/`.

### 1.2 Solution structure
```
home-improvements/
├── documentation/
├── src/
│   └── HomeImprovements.Web/
├── tests/
│   └── HomeImprovements.Tests/
├── HomeImprovements.sln
├── Directory.Build.props
└── README.md
```

Commands (for reference):
```
dotnet new sln -n HomeImprovements
dotnet new blazor -n HomeImprovements.Web -o src/HomeImprovements.Web --interactivity Server --auth Individual --use-program-main false
dotnet new xunit -n HomeImprovements.Tests -o tests/HomeImprovements.Tests
dotnet sln add src/HomeImprovements.Web tests/HomeImprovements.Tests
```
The `--auth Individual` template generates the Identity components (login, manage account)
and `ApplicationDbContext`. They are adapted in Steps 02 and 03.

### 1.3 Directory.Build.props
- `TargetFramework` = `net10.0`
- `Nullable` = `enable`, `ImplicitUsings` = `enable`
- `TreatWarningsAsErrors` = `true` (at minimum for nullable warnings)
- `LangVersion` = `latest`

### 1.4 NuGet packages (Web project)
| Package | Purpose |
|---------|---------|
| `MudBlazor` | UI components, icons, theming |
| `Microsoft.EntityFrameworkCore.SqlServer` | SQL Server provider |
| `Microsoft.EntityFrameworkCore.Tools` | Migrations |
| `Microsoft.AspNetCore.Identity.EntityFrameworkCore` | Identity stores (from template) |
| `Microsoft.AspNetCore.Diagnostics.EntityFrameworkCore` | Dev migration error page |

### 1.5 MudBlazor integration
- `builder.Services.AddMudServices()` in `Program.cs`.
- Add the MudBlazor CSS/JS references and the Roboto font to `App.razor`.
- Add `@using MudBlazor` to `_Imports.razor`.
- Remove Bootstrap from the main layout. The Identity pages are restyled in Step 03.
- Add `MudThemeProvider`, `MudPopoverProvider`, `MudDialogProvider` and `MudSnackbarProvider` to `MainLayout`.

### 1.6 Czech culture
- Configure `RequestLocalizationOptions` with a single supported culture, `cs-CZ`, as the default.
- Set `CultureInfo.DefaultThreadCurrentCulture` and `DefaultThreadCurrentUICulture` to `cs-CZ`.
- Set `<html lang="cs">` in `App.razor`.
- Create a `Resources/MudBlazorCzechLocalizer.cs` (an implementation of `MudLocalizer`) for built-in MudBlazor strings (table pager, date picker and so on).

### 1.7 Configuration
`appsettings.json`:
```json
{
  "ConnectionStrings": {
    "DefaultConnection": "Server=localhost;Database=HomeImprovements;Trusted_Connection=True;TrustServerCertificate=True;MultipleActiveResultSets=true"
  },
  "Seed": {
    "AdminEmail": "admin@home.local",
    "AdminDisplayName": "Administrátor"
  }
}
```
- The admin's initial password is **not** stored in `appsettings.json`. Use **User Secrets** in development (`dotnet user-secrets set "Seed:AdminPassword" "..."`) and an environment variable in production.

## Deliverables
- A solution that builds with `dotnet build`.
- `dotnet run` shows the template page inside a MudBlazor layout.
- An initial git commit.

## Acceptance criteria
- [ ] `dotnet build` succeeds with no warnings.
- [ ] The app starts, and the browser shows `<html lang="cs">`.
- [ ] MudBlazor components render (e.g. a test `MudButton`).
- [ ] The repository has `.gitignore`, `README.md`, `documentation/` and its first commit.
