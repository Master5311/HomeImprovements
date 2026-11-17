# Home Improvements – Development Overview

## 1. Purpose

**Home Improvements** is a web application for recording housework done by family members.
Each household activity is worth a set number of **story points (SP)**. Members log the
activities they finish. An overview page shows each member's progress for the current week
against a weekly limit (default **20 SP**).

## 2. Functional requirements

| # | Requirement | Covered in step |
|---|-------------|-----------------|
| F1 | User accounts use native ASP.NET Core Identity | 03 |
| F2 | All data is visible to signed-in users only | 03, 04 |
| F3 | Admin users manage accounts (create, edit, deactivate, reset password, admin role) | 05 |
| F4 | Admin users manage the activity list (name, story points, icon, active flag) | 06 |
| F5 | Admin configures the weekly limit (default 20 SP) | 07 |
| F6 | A user picks one activity from a dropdown and confirms it is done; the record is stored with a timestamp | 08 |
| F6a | A user can log an activity for an earlier day **within the current week** (Monday to today) | 08 |
| F7 | Overview page: every user's weekly progress compared to the weekly limit | 09 |
| F8 | A user can undo their own entry on the same day | 10 |
| F9 | Admin can edit or delete any entry | 10 |
| F10 | Users can browse the history of past weeks | 10 |

## 3. Non-functional requirements

- **Platform:** .NET web application that runs in a browser on desktop, laptop and phone (responsive, mobile-first).
- **Storage:** Microsoft SQL Server on `localhost`.
- **Look and feel:** blue colour scheme, with icons to make the app easier to use.
- **Language:** the UI is **Czech only** (culture `cs-CZ`). The one exception is the app name, which stays in English: **"Home improvements"**.
- **Transport:** **HTTPS** everywhere, including on the home network, with a Let's Encrypt certificate for a domain you own (Step 13).
- **Security:** every page except login requires authentication, and admin pages require the `Admin` role.

## 4. Decisions

| Topic | Decision | Reason |
|-------|----------|--------|
| Runtime | **.NET 10 (LTS)** | Current long-term support release |
| UI framework | **Blazor Web App, Interactive Server render mode** | C# end to end, no separate JS framework, a good fit for a small family app |
| Component library | **MudBlazor** (Material Design + Material icons) | Ready-made responsive components, simple blue theming, built-in icon set |
| Data access | **Entity Framework Core 10** + SQL Server provider, code-first migrations | Standard for .NET, integrates with Identity |
| Database | `localhost` SQL Server instance, database `HomeImprovements` | Requirement |
| Accounts | **The admin creates accounts.** Public registration is disabled. The first admin is seeded at startup. | Closed family app |
| Week definition | **Monday 00:00 to Sunday 23:59:59** in time zone **Europe/Prague**. Timestamps are stored in **UTC**. | ISO week, correct across DST changes |
| Story points on an entry | **Copied into the entry** when the entry is created | Later changes to an activity's points don't rewrite history |
| Deleting activities | **Soft delete** (deactivate) once an activity has entries | Keeps history intact |
| Deactivating users | Soft deactivate (flag plus Identity lockout) | Keeps history intact |
| App name on screen | **"Home improvements"** (English). All other texts are Czech. | Your decision |
| Logging past days | The user picks a day from **Monday of the current week to today**. Future days and earlier weeks aren't allowed (only the admin can set those). | Your decision |
| Undo own entry | Allowed until the end of the local calendar day **on which the entry was created** (`CreatedAtUtc`), whatever day it was logged for | Fixes mistakes without letting people edit history freely |
| HTTPS | Required. A **domain you own + a Let's Encrypt certificate** obtained with a DNS-01 challenge. The app is reachable only on the LAN. | Your decision. Every device trusts the certificate, with no installs on phones. |
| Admin entry management | Admin can edit (activity, date/time) and delete any entry | Requirement |
| History | Overview has previous/next week navigation | Requirement |
| Tests | xUnit + bUnit (components) + EF Core SQLite in-memory/Testcontainers for integration | Standard tooling |

## 5. Architecture

```
Browser (desktop / phone)
        │  HTTPS + SignalR (Blazor Server circuit)
        ▼
HomeImprovements.Web  (ASP.NET Core, .NET 10)
 ├── Components/        Blazor pages & shared components (MudBlazor)
 │    ├── Account/      Identity pages (login, logout, manage) – Czech
 │    ├── Pages/        Overview, Record activity, History
 │    └── Admin/        Users, Activities, Settings
 ├── Domain/            Entities (Activity, ActivityCompletion, AppSettings, ApplicationUser)
 ├── Data/              ApplicationDbContext, configurations, migrations, seeding
 ├── Services/          ActivityService, CompletionService, OverviewService,
 │                      SettingsService, UserAdminService, WeekCalculator
 └── Resources/         Czech texts (MudBlazor localizer)
        │  EF Core
        ▼
SQL Server (localhost) – database HomeImprovements
```

There is a single web project with clear folders, because a separate project per layer
would be over-engineering for an app this size. Business logic lives in **services**, and
Blazor components only call services. This keeps the logic testable.

## 6. Data model (summary)

```
AspNetUsers (ApplicationUser : IdentityUser)
  + DisplayName      nvarchar(100)  required
  + IsActive         bit            default 1
  + CreatedAtUtc     datetime2

AspNetRoles: "Admin"

Activities
  Id                 int PK
  Name               nvarchar(100)  required, unique
  Description        nvarchar(500)  null
  StoryPoints        int            required, 1..100
  Icon               nvarchar(100)  null   (MudBlazor icon key)
  IsActive           bit            default 1
  SortOrder          int            default 0
  CreatedAtUtc       datetime2

ActivityCompletions
  Id                 int PK
  UserId             nvarchar(450)  FK → AspNetUsers
  ActivityId         int            FK → Activities
  StoryPoints        int            copied from activity
  CompletedAtUtc     datetime2      indexed
  CreatedAtUtc       datetime2
  ModifiedAtUtc      datetime2      null
  ModifiedByUserId   nvarchar(450)  null

AppSettings (single row, Id = 1)
  WeeklyLimitStoryPoints  int   default 20
  TimeZoneId              nvarchar(64) default "Europe/Prague"
```

See [02-database-and-domain-model.md](02-database-and-domain-model.md) for details.

## 7. Pages (sitemap)

| Route | Czech title | Access |
|-------|-------------|--------|
| `/Account/Login` | Přihlášení | anonymous |
| `/` | Přehled (weekly overview) | signed in |
| `/zaznam` | Zaznamenat činnost (record activity) | signed in |
| `/historie` | Moje historie (my entries) | signed in |
| `/admin/uzivatele` | Správa uživatelů | Admin |
| `/admin/cinnosti` | Správa činností | Admin |
| `/admin/zaznamy` | Správa záznamů | Admin |
| `/admin/nastaveni` | Nastavení | Admin |
| `/Account/Manage` | Můj účet (change password) | signed in |

## 8. Development steps

Each step produces a working, runnable app and ends with acceptance criteria.

| Step | File | Result |
|------|------|--------|
| 01 | [01-project-setup.md](01-project-setup.md) | Solution, tooling, git, MudBlazor, Czech culture |
| 02 | [02-database-and-domain-model.md](02-database-and-domain-model.md) | Entities, DbContext, first migration on localhost SQL |
| 03 | [03-identity-and-authentication.md](03-identity-and-authentication.md) | Login/logout, no public registration, Admin role, seeded admin, global auth |
| 04 | [04-layout-theme-and-navigation.md](04-layout-theme-and-navigation.md) | Blue MudBlazor theme, responsive layout, menu with icons |
| 05 | [05-admin-user-management.md](05-admin-user-management.md) | Admin CRUD for family members |
| 06 | [06-admin-activity-management.md](06-admin-activity-management.md) | Admin CRUD for activities with story points and icons |
| 07 | [07-admin-settings-weekly-limit.md](07-admin-settings-weekly-limit.md) | Configurable weekly limit (default 20) |
| 08 | [08-record-activity.md](08-record-activity.md) | Dropdown + confirm button, timestamped entry |
| 09 | [09-weekly-overview.md](09-weekly-overview.md) | Progress of every user vs. weekly limit |
| 10 | [10-history-undo-and-entry-management.md](10-history-undo-and-entry-management.md) | Past weeks, undo own entry, admin edit/delete |
| 11 | [11-responsive-polish-and-accessibility.md](11-responsive-polish-and-accessibility.md) | Mobile UX, PWA-lite, accessibility, error handling |
| 12 | [12-testing.md](12-testing.md) | Unit, component and integration tests |
| 13 | [13-local-deployment-and-operations.md](13-local-deployment-and-operations.md) | Running on the home network (IIS/Kestrel), backups |

## 9. Definition of done (for every step)

- The code builds with no warnings (`TreatWarningsAsErrors` for nullable warnings).
- Any new business logic has unit tests.
- All UI texts are in Czech.
- The page works at 360 px (phone) and 1440 px (desktop) widths.
- Any database change is a reviewed EF Core migration.
- Changes are committed to git with a meaningful message.

## 10. Open questions (to decide later)

- Should the overview show a running total or a leaderboard across weeks or months?
- Which domain and DNS provider will be used for the certificate? This is needed before Step 13.
- Should an admin account that is not a family member (a purely technical account) be left out of the weekly overview? Today every active account is shown, so such an account would appear with 0 SP. A "takes part in the overview" switch per user would solve it.

## 11. Resolved questions

| Question | Answer |
|----------|--------|
| App name shown on screen | "Home improvements" (English) |
| Can a user log an activity for a past day? | Yes, any day from Monday of the current week to today |
| HTTPS on the home network? | Yes, with your own domain and a Let's Encrypt certificate |
