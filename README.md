# Home improvements

A web app for recording housework done by family members. Each activity is worth a number of
story points. Members log what they finished, and an overview compares each member's weekly
total with a weekly limit (20 SP by default).

- Stack: .NET 10, Blazor Web App (Interactive Server), MudBlazor, EF Core, SQL Server, ASP.NET Core Identity
- UI language: Czech (the app name stays "Home improvements")
- Development plan: [documentation/](documentation/00-overview.md)

## Prerequisites

- .NET 10 SDK
- SQL Server on `localhost` (Windows authentication)
- EF Core CLI: `dotnet tool install --global dotnet-ef`
- A trusted development certificate: `dotnet dev-certs https --trust`

## Run locally

```powershell
# one-time: initial admin password (stored outside the repository)
dotnet user-secrets set "Seed:AdminPassword" "<password>" --project src/HomeImprovements.Web

dotnet run --project src/HomeImprovements.Web
```

The app runs at https://localhost:7033.

## Tests

```powershell
dotnet test
```
