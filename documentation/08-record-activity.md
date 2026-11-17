# Step 08 – Record a Finished Activity

## Goal
The core feature: a signed-in user picks **one activity from a dropdown** and clicks a
button to confirm they finished it. The entry is stored in the database with a timestamp.
The user can also say the activity was done on an **earlier day of the current week**.

Route: `/zaznam` – any signed-in user. The page is also reachable from the "+" button in
the mobile bottom navigation and from the overview page.

## Tasks

### 8.1 Service (`Services/CompletionService.cs`)
| Method | Behaviour |
|--------|-----------|
| `RecordAsync(userId, activityId, DateOnly? day)` | Checks that the activity exists and is active, and that `day` is valid (see 8.1a). Then it creates an `ActivityCompletion` with `StoryPoints = activity.StoryPoints`, `CreatedAtUtc = TimeProvider.GetUtcNow()`, and `CompletedAtUtc` calculated as in 8.1a. |
| `GetMyRecentAsync(userId, count)` | The user's last N entries, for the "recently recorded" list |

### 8.1a Logging a past day of the current week
- `day` is a local date (Europe/Prague). `null` means today.
- Allowed range: **Monday of the current week ≤ day ≤ today**, using `WeekCalculator` (Step 09).
  The server rejects future days and days from earlier weeks with "Činnost lze zaznamenat jen pro dny aktuálního týdne."
- `CompletedAtUtc`:
  - **today** → the current instant
  - **past day** → that local date combined with the **current local time of day**, converted to UTC. The resulting time is always in the past and always falls inside the chosen day. No extra time input is needed.
- `CreatedAtUtc` is always the real moment of recording. Together with `CompletedAtUtc`, this shows when an entry was backdated.
- Edge case: on Monday only "today" is allowed. The day selector is hidden or shows a single option.
- Entries for earlier weeks can only be made by the admin (Step 10.4).

### 8.1b General rules
- Use `TimeProvider` (built into .NET 8+) instead of `DateTime.UtcNow`, so tests can control time.
- The user ID **always** comes from the authenticated user (`ICurrentUserService`) and is never taken from a parameter the client controls.
- **Double-submit protection:** disable the button while the save is running. Optionally the server also rejects an identical entry (same user and activity) within 10 seconds.

### 8.2 UI
Layout (mobile first):
```
┌───────────────────────────────────────┐
│  ✚ Zaznamenat činnost                 │
├───────────────────────────────────────┤
│  Činnost                         ▼    │  ← MudSelect / MudAutocomplete
│  [🧹 Vysávání              3 SP]      │     icon + name + SP chip per item
│                                       │
│  Kdy?  (Dnes) (Včera) (Po) (Út) …     │  ← day chips, current week only
│                                       │
│  Tento týden máš: 12 / 20 SP  ▓▓▓▓░░  │  ← small personal progress
│                                       │
│  [ ✔  HOTOVO – POTVRDIT ]             │  ← large primary button, full width
├───────────────────────────────────────┤
│  Naposledy zaznamenáno                │
│  🧹 Vysávání    3 SP   dnes 14:32  ↶  │  ← undo icon (Step 10)
│  🍽 Mytí nádobí 2 SP   dnes 09:10  ↶  │
└───────────────────────────────────────┘
```
- **Dropdown:** `MudSelect<int>` with a custom item template (icon, name, SP chip). If the list is long (> 15 items), use a `MudAutocomplete` with search instead.
- **Day selector ("Kdy?"):** a `MudChipSet` with one chip per day from Monday of the current week to today. "Dnes" is selected by default, and yesterday is labelled "Včera". Other days show the short Czech weekday and date, e.g. "Po 16. 11.". Future days aren't shown. The chips are large enough to tap on a phone.
- **Confirm button:** `MudButton Variant.Filled Color.Primary FullWidth Size.Large` with the `CheckCircle` icon and the label "Hotovo – potvrdit". It's disabled until an activity is selected.
- **Confirmation step:** to avoid accidental taps, the save happens on a single click, but the button is clearly labelled and the user can undo the entry the same day (Step 10). No extra modal is shown, because it would slow down the phone experience. *(If you'd prefer a modal confirmation, tell us and we'll add it.)*
- **After saving:**
  - A success snackbar: "Zaznamenáno: Vysávání (+3 SP)" with a "Zpět" action that undoes the entry.
  - For a past day, the snackbar names the day: "Zaznamenáno na pondělí 16. 11.: Vysávání (+3 SP)".
  - The dropdown resets, the day selector goes back to "Dnes", and the personal progress updates.
  - If this entry reaches the weekly limit, show a celebration message ("Splněno! 🎉 Týdenní limit dosažen.").
- Empty state: if there are no active activities, show "Zatím nejsou definovány žádné činnosti. Kontaktujte administrátora."

### 8.3 Timestamp display
- Convert `CompletedAtUtc` to Europe/Prague local time with a `IDateTimeDisplay` helper.
- Use Czech formatting: "dnes 14:32", "včera 09:10", otherwise "po 17. 11. 14:32".

## Deliverables
- `CompletionService` with unit tests.
- The record-activity page.

## Acceptance criteria
- [x] A user selects an activity, clicks the button, and a row appears in `ActivityCompletions` with the correct UserId, ActivityId, SP and a UTC timestamp.
- [x] The button is disabled when nothing is selected. While the save is running it shows "Ukládám…" and ignores further clicks. *(It is deliberately not `disabled` then, see the notes.)*
- [x] Inactive activities aren't listed. Posting an inactive activity ID is rejected on the server.
- [x] A user can log an activity for any day from Monday of the current week to today, and it counts in the current week.
- [x] The server rejects a future day or a day from a previous week, even when the service is called directly.
- [x] For a backdated entry, `CompletedAtUtc` falls on the chosen local day and `CreatedAtUtc` is the real recording time. *(In the browser test the entry for Monday was stored as Monday 20:53 UTC, created Tuesday 20:53 UTC.)*
- [x] The page is easy to use with one hand on a 360 px wide phone. *(Checked at 360 px and 320 px: nothing scrolls sideways, the confirm button is 56 px tall and above the bottom bar, the day buttons are at least 44 px tall.)*

The page was also checked end to end in a real browser (headless Edge, 14 steps) as a member and as the admin.

## Implementation notes (where the result differs from the plan)

- **`WeekCalculator` was built here, not in Step 09.** The rule "Monday to today" needs it. It has the whole Step 09 interface (`GetWeek` for a moment, a date or an ISO year and week, `Previous`, `Next`) with tests for the daylight saving weeks (167 and 169 hours), the ISO year boundary (week 53 of 2026) and the exact half-open boundaries. The year is called `IsoYear`. Step 09 reuses it.
- **The user is never a parameter.** The plan listed `RecordAsync(userId, ...)` but also said the id must not come from the client. The service takes the user from the signed-in session: `RecordAsync(activityId, day)`, `GetMyRecentAsync(count)`.
- **`RecordAsync` returns more than the entry:** the new weekly total, the limit and whether this very entry reached the limit. The page uses it for the "Splněno!" message (shown once, when the limit is reached, not on every later entry).
- **`GetRecordingContextAsync`** gives the page today, the choosable days (Monday up to today, in the household's time zone), the user's points this week, the limit and the time zone. "Today" is decided on the server, so a page left open over midnight can't offer a wrong day.
- **Backdating.** A past day gets the *current time of day* on that day. A time that doesn't exist (the hour skipped when clocks go forward) moves forward an hour, one that happens twice means the first. Because a daylight saving change always falls on a Sunday and a past day is never a Sunday, this only matters for other time zones, but it is tested.
- **Double submit, in two places.** The page ignores clicks while a save runs. The server also refuses the same activity for the same day by the same user within 10 seconds. A different day doesn't count, so one activity for Monday, Tuesday and Wednesday in a row works.
- **The confirm button is not `disabled` while saving.** A disabled button loses keyboard focus (found in Step 06). It shows a spinner icon and "Ukládám…" and a second click is ignored in code. After a save, focus moves to the activity picker, so the next entry is quick.
- **Dropdown or search.** Up to 15 activities a `MudSelect` with icon, name and SP chip. More than that, a `MudAutocomplete` that searches as you type.
- **Search without diacritics.** The first version used the Czech collation, where ř, č, š and ž are letters of their own, so "vareni" did not find "Vaření". All searches now go through `TextSearch` (any case, with or without marks). **The same bug was fixed on the users page (Step 05).**
- **No "Zpět" button yet.** Undoing an entry (the same-day rule, the undo icons in the list) is Step 10. Until then the snackbar has no "Zpět" action and the recent list no undo icon.
- **Time formatting** is `DateTimeDisplay.FormatWhen` ("dnes 14:32", "včera 9:10", "po 16. 11. 9:10") and not an `IDateTimeDisplay` interface. The snackbar for a past day uses the right Czech ending ("na **středu** 18. 11.").
- **Monday.** Only "Dnes" exists then, so the "Kdy?" row is hidden.

### Found by the browser test and fixed
- Search without diacritics did not work for ř, č, š, ž (see above), on this page and on the users page.
- At 360 px the logout icon in the top bar was cut off (a Step 04 layout problem). The title now shrinks with an ellipsis, down to 320 px.
