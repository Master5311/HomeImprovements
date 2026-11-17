# Step 07 – Admin: Settings (Weekly Limit)

## Goal
An admin can configure the weekly story point limit. The default is **20 SP**. The
setting applies to all users, and the overview uses it as the target.

Route: `/admin/nastaveni` – policy `AdminOnly`.

## Tasks

### 7.1 Service (`Services/SettingsService.cs`)
| Method | Behaviour |
|--------|-----------|
| `GetAsync()` | Returns `AppSettings` (row Id = 1), cached in `IMemoryCache` |
| `UpdateWeeklyLimitAsync(int)` | Validates 1–1000, saves, and invalidates the cache |

- If the row is missing (it shouldn't be, after seeding), create it with the defaults (20, `Europe/Prague`).
- `TimeZoneId` isn't editable in the UI for now. It's shown read-only, so the value is documented.

### 7.2 Limit semantics
- The **current** limit applies to every week, including past weeks in the history view.
- *Optional later:* if historical accuracy is needed, add a `WeeklyLimitHistory` table (EffectiveFromUtc, Limit) and resolve the limit per week. This isn't in scope now.

### 7.3 UI
- A `MudCard` titled "Týdenní limit" with the `Flag` icon:
  - `MudNumericField<int>` labelled "Týdenní limit (SP)", min 1, max 1000
  - Help text: "Počet story pointů, které by měl každý člen rodiny za týden splnit."
  - An "Uložit" button and a success snackbar.
- An info card (read-only): "Týden začíná v pondělí 00:00 (Europe/Prague)."

## Deliverables
- `SettingsService` with unit tests.
- The settings page.

## Acceptance criteria
- [x] On a fresh database the limit is 20.
- [x] The admin changes the limit to 25 and everyone gets the new value straight away (`SettingsService.GetAsync` serves it, the cache is dropped on every change). *The overview page that shows it arrives in Step 09, which will check this on screen.*
- [x] Invalid values (0, negative, > 1000) are rejected with a Czech message.

Also checked in a real browser (headless Edge, 13 steps): the default, an unchanged save, a change that survives a reload, four invalid values, both ends of the range, and a phone screen.

## Implementation notes (where the result differs from the plan)

- **Reading is for server code and is not guarded.** `GetAsync()` is called by the overview and the week calculation, which are already behind the sign-in. Only changing the limit needs an admin (`AdminGuard`, database-backed, so a stale cookie of a demoted admin is refused).
- **Cache.** The settings are cached in `IMemoryCache` and the cache is dropped on every change, so the new limit is visible at once. There is also a 5-minute expiry as a safety net, in case the value were ever changed outside the app.
- **No Min/Max on the number field.** MudBlazor would silently turn a typed 2000 into 1000, so the Czech message from the plan would never appear. Without them the validation rule shows *Týdenní limit musí být celé číslo od 1 do 1000.*, and the service checks the range again.
- **Save button.** It stays enabled (a disabled button loses keyboard focus, see Step 06). Saving the value that is already set only says *Limit se nezměnil.*
- **Time zone** is shown read-only inside the week information (*Týden začíná v pondělí v 00:00 (časové pásmo Europe/Prague)*), not editable.
- **The limit is global and current.** A change applies to every week, past ones included (7.2).
