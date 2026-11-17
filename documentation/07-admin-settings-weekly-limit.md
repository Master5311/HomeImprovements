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
- [ ] On a fresh database the limit is 20.
- [ ] The admin changes the limit to 25, and the overview shows the new target right away (after a refresh).
- [ ] Invalid values (0, negative, > 1000) are rejected with a Czech message.
