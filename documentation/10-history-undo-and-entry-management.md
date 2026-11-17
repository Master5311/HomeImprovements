# Step 10 – History, Undo and Entry Management

## Goal
- Users can browse **past weeks** in the overview and see their own entry history.
- A user can **undo their own entry** until the end of the same local day.
- An admin can **edit or delete any entry**.

## Tasks

> **Do not forget (from Step 09):** every change to an entry (undo, admin edit, admin delete, admin add) must call `OverviewNotifier.NotifyChanged()`, so the open overview pages update by themselves.

### 10.1 History of past weeks (overview)
- This is already prepared in Step 09: the previous and next buttons and the `rok`/`tyden` query parameters.
- Add a week picker (`MudDatePicker`): selecting any date jumps to that date's week.
- Past weeks use the **current** limit (see Step 07, 7.2).

### 10.2 My history page (`/historie`)
- Shows the signed-in user's entries grouped by week (newest first), with a weekly subtotal against the limit.
- Each row shows: the activity icon and name, a SP chip, and the local date and time.
- Paging or "Načíst další" (load more): 4 weeks at a time.
- Filters: activity (multi-select) and date range.
- The undo action is visible on rows that can still be undone (see 10.3).

### 10.3 Undo own entry
- Rule: a user may delete **their own** entry if `CreatedAtUtc` (when it was recorded) converted to local time is the **current local date** (Europe/Prague). This is enforced in `CompletionService.UndoAsync(userId, completionId)`.
  - The rule uses `CreatedAtUtc` rather than `CompletedAtUtc`, so an entry backdated to Monday (Step 08) can still be undone on the day it was recorded.
- Where you can undo:
  - The snackbar "Zpět" action straight after recording (Step 08).
  - The `Undo` icon button in the "Naposledy zaznamenáno" list and on the history page.
- Ask for confirmation with a dialog: "Opravdu zrušit záznam *Vysávání* (3 SP)?"
- A physical delete is acceptable here. Optionally log it to `ILogger` at Information level for traceability.
- The server rejects with 403 or a domain error if the entry belongs to another user or is from a previous day.

### 10.4 Admin: entry management (`/admin/zaznamy`)
- A table of all entries (server-side paging with `MudTable ServerData`) with these columns: date and time, user, activity, SP, a "Upraveno" indicator (when `ModifiedAtUtc` is set), a "Zpětně" indicator (when the entry was backdated, i.e. `CompletedAtUtc` and `CreatedAtUtc` fall on different local days), and actions.
- Unlike users, the admin may set **any** date, including earlier weeks.
- Filters: user, activity, week or date range.
- **Edit dialog:**
  - User (select) – lets the admin reassign an entry logged under the wrong person
  - Activity (select, including inactive ones)
  - SP – prefilled from the entry. A "Převzít body z činnosti" button reloads them from the selected activity. The admin may also override SP manually.
  - Date and time (local) – `MudDatePicker` + `MudTimePicker`, converted to UTC on save
  - Saving sets `ModifiedAtUtc` and `ModifiedByUserId`
- **Delete:** a confirmation dialog, then a physical delete.
- *Optional:* "Přidat záznam" (add entry) for another user, e.g. when a child forgot to record a chore. `CreatedAtUtc` is set to now, and `ModifiedByUserId` is set to the admin.
- Service methods: `AdminQueryAsync(filter, paging)`, `AdminUpdateAsync(dto, adminId)`, `AdminDeleteAsync(id)` – all with authorisation checks in the service as well (defence in depth), not only in the UI.

### 10.5 Concurrency
- Add a `rowversion` column (`[Timestamp] byte[] RowVersion`) to `ActivityCompletion` and `Activity`, so two admins editing at once don't silently overwrite each other. On a conflict, show "Záznam byl mezitím změněn, načtěte jej znovu." (This needs a migration in this step.)

## Deliverables
- The history page, undo, and the admin entries page.
- A migration for `RowVersion`.
- Unit tests for the undo rules (same day, owner only, around midnight and DST).

## Acceptance criteria
- [ ] Users can open any past week in the overview and see the correct totals.
- [ ] A user can undo their own entry from today, and can't undo yesterday's entry or another user's entry (also when the API or service is called directly).
- [ ] The admin can change an entry's activity, SP, user and date, and the weekly totals update.
- [ ] The admin can delete any entry.
- [ ] Edited entries show the "Upraveno" indicator in the admin view.
