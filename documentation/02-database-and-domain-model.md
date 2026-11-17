# Step 02 – Database and Domain Model

## Goal
Define the domain entities and the EF Core `ApplicationDbContext`, and create the first
migration on the localhost SQL Server database `HomeImprovements`.

## Tasks

### 2.1 Entities (`Domain/`)

**ApplicationUser** (extends `IdentityUser`)
| Property | Type | Notes |
|----------|------|-------|
| `DisplayName` | `string` (100) | Required. Shown everywhere instead of the e-mail address. |
| `IsActive` | `bool` | Default `true`. Inactive users can't sign in and are hidden from the overview. |
| `CreatedAtUtc` | `DateTime` | |
| `Completions` | `ICollection<ActivityCompletion>` | Navigation |

**Activity**
| Property | Type | Notes |
|----------|------|-------|
| `Id` | `int` | PK |
| `Name` | `string` (100) | Required, unique |
| `Description` | `string?` (500) | Optional |
| `StoryPoints` | `int` | Required, 1–100 |
| `Icon` | `string?` (100) | Key of a MudBlazor icon, e.g. `Icons.Material.Filled.CleaningServices` |
| `IsActive` | `bool` | Inactive activities are hidden from the dropdown |
| `SortOrder` | `int` | Order in the dropdown |
| `CreatedAtUtc` | `DateTime` | |

**ActivityCompletion**
| Property | Type | Notes |
|----------|------|-------|
| `Id` | `int` | PK |
| `UserId` | `string` | FK → `AspNetUsers`, required |
| `ActivityId` | `int` | FK → `Activities`, required |
| `StoryPoints` | `int` | **Copied** from `Activity.StoryPoints` when the entry is created |
| `CompletedAtUtc` | `DateTime` | When the activity was finished (UTC) |
| `CreatedAtUtc` | `DateTime` | When the record was created |
| `ModifiedAtUtc` | `DateTime?` | Set when the admin edits the entry |
| `ModifiedByUserId` | `string?` | The admin who edited the entry |

**AppSettings** (single row, `Id = 1`)
| Property | Type | Notes |
|----------|------|-------|
| `Id` | `int` | Always 1 |
| `WeeklyLimitStoryPoints` | `int` | Default **20**, range 1–1000 |
| `TimeZoneId` | `string` (64) | Default `Europe/Prague` |

### 2.2 DbContext (`Data/ApplicationDbContext.cs`)
- `ApplicationDbContext : IdentityDbContext<ApplicationUser>`
- `DbSet<Activity> Activities`, `DbSet<ActivityCompletion> ActivityCompletions`, `DbSet<AppSettings> AppSettings`
- Put the Fluent API configuration in separate `IEntityTypeConfiguration<T>` classes (`Data/Configurations/`).

### 2.3 Constraints and indexes
- `Activities.Name`: unique index.
- `ActivityCompletions (CompletedAtUtc)`: index, for weekly range queries.
- `ActivityCompletions (UserId, CompletedAtUtc)`: composite index, for per-user history.
- FKs use `DeleteBehavior.Restrict`, so the database never cascades deletes into history.
- Check constraints: `StoryPoints > 0`, `WeeklyLimitStoryPoints > 0`.
- All `DateTime` values are stored as UTC. Add a value converter that sets `DateTimeKind.Utc` on read.

### 2.4 Seed data (`HasData` / startup seeder)
- An `AppSettings` row with `WeeklyLimitStoryPoints = 20` and `TimeZoneId = "Europe/Prague"`.
- An `Admin` role (in Step 03).
- Optional starter activities (Czech), which the admin can edit later:

| Name | SP | Icon |
|------|----|------|
| Vysávání | 3 | `CleaningServices` |
| Mytí nádobí | 2 | `Kitchen` |
| Vynesení odpadků | 1 | `DeleteOutline` |
| Praní prádla | 3 | `LocalLaundryService` |
| Žehlení | 4 | `Iron` |
| Vaření | 5 | `SoupKitchen` |
| Úklid koupelny | 5 | `Bathtub` |
| Nákup | 3 | `ShoppingCart` |
| Sekání trávy | 5 | `Grass` |
| Venčení psa | 2 | `Pets` |

### 2.5 Registration and migrations
- `builder.Services.AddDbContextFactory<ApplicationDbContext>(o => o.UseSqlServer(...))`. In Blazor Server, use **`IDbContextFactory`** in services so that a long-lived circuit doesn't share one DbContext.
- `dotnet ef migrations add InitialCreate -p src/HomeImprovements.Web`
- `dotnet ef database update`
- In Development, apply migrations automatically at startup (`Database.MigrateAsync()`). In Production, apply them with an explicit command or script (see Step 13).

## Deliverables
- Entity classes, configurations, the DbContext, and the `InitialCreate` migration.
- The `HomeImprovements` database exists on localhost with the Identity tables and the domain tables.

## Acceptance criteria
- [ ] `dotnet ef database update` creates the database on `localhost`.
- [ ] The tables `Activities`, `ActivityCompletions`, `AppSettings` and `AspNet*` exist with the indexes listed above.
- [ ] `AppSettings` has one row with limit 20.
- [ ] Deleting an `Activity` that has entries fails at the database level (Restrict).
