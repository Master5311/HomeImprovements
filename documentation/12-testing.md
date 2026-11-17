# Step 12 – Testing Strategy

Tests are written **alongside each step**. This step brings them together, fills the gaps,
and adds the end-to-end checks.

## Test project
`tests/HomeImprovements.Tests` (xUnit), with these packages:
| Package | Purpose |
|---------|---------|
| `xunit`, `xunit.runner.visualstudio` | Test framework |
| `FluentAssertions` (or `Shouldly`) | Readable assertions |
| `bunit` | Blazor component tests |
| `MudBlazor` (test setup with `AddMudServices`) | Rendering MudBlazor in bUnit |
| `Microsoft.EntityFrameworkCore.Sqlite` | Fast relational in-memory DB for service tests |
| `Testcontainers.MsSql` *(optional)* | Integration tests against real SQL Server |
| `Microsoft.AspNetCore.Mvc.Testing` | `WebApplicationFactory` for auth/endpoint tests |
| `Microsoft.Extensions.TimeProvider.Testing` | `FakeTimeProvider` |

## Unit tests (must have)
| Area | Cases |
|------|-------|
| `WeekCalculator` | Monday start; Sunday 23:59 vs Monday 00:00; DST in March and October; ISO week 1 and weeks 52/53; previous and next |
| `CompletionService.RecordAsync` | SP copied; inactive activity rejected; user ID taken from the current user; timestamp from `TimeProvider`; past day of the current week OK; future day rejected; day from the previous week rejected; on Monday only today is allowed; backdated `CompletedAtUtc` falls on the chosen local day (also across DST) |
| `CompletionService.UndoAsync` | Own entry created today OK (including an entry backdated to Monday); entry created yesterday rejected; another user's entry rejected; 23:59 → 00:01 boundary |
| `OverviewService` | Users with 0 SP included; sum per user; percent > 100; status thresholds; inactive users excluded |
| `SettingsService` | Default 20; validation 1–1000; cache invalidation |
| `ActivityService` | Unique names; SP range; delete blocked when entries exist |
| `UserAdminService` | Can't deactivate self; can't remove the last admin; duplicate e-mail |

## Component tests (bUnit)
- Record page: the button is disabled until something is selected; clicking it calls the service; a snackbar appears.
- Overview: renders one progress row per member; the colour or icon matches the status.
- NavMenu: the admin group is hidden for non-admins.

## Integration tests (WebApplicationFactory)
- An anonymous request to `/` → redirect to `/Account/Login`.
- An anonymous request to `/Account/Register` → 404.
- An HTTP request → redirected to HTTPS. The Identity cookie has the `Secure` flag.
- A non-admin request to `/admin/uzivatele` → access denied.
- Seeding creates the Admin role and the admin user.

## Manual end-to-end checklist (before each release)
1. Sign in as the admin, create two members, and create three activities.
2. Sign in as a member on a phone, record two activities (one for today, one for an earlier day this week), and undo one.
3. Check that the overview shows the correct totals for both members.
4. As the admin, change the limit to 10. A member's progress shows as done once they have 10 SP.
5. As the admin, edit an entry's date to last week. It moves to last week's history.
6. Deactivate a member. They can't sign in and disappear from the current overview.

## CI (optional)
- A GitHub Actions or Azure DevOps pipeline: `dotnet build`, then `dotnet test`, on every push.

## Acceptance criteria
- [ ] `dotnet test` is green.
- [ ] Coverage of `Services/` is at least 80 %.
- [ ] The manual checklist passes.
