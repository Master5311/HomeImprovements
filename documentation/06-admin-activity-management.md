# Step 06 – Admin: Activity Management

## Goal
An admin maintains the list of household activities, each with a name, a story point
value, an icon and an active flag.

Route: `/admin/cinnosti` – policy `AdminOnly`.

## Tasks

### 6.1 Service (`Services/ActivityService.cs`)
| Method | Behaviour |
|--------|-----------|
| `GetAllAsync(includeInactive)` | Ordered by `SortOrder`, then `Name` |
| `GetActiveForSelectionAsync()` | Active activities only, for the dropdown in Step 08 |
| `CreateAsync(dto)` | Validates and inserts |
| `UpdateAsync(dto)` | Updates name, description, SP, icon and sort order |
| `SetActiveAsync(id, bool)` | Activates or deactivates |
| `DeleteAsync(id)` | Physical delete **only if the activity has no completions**. Otherwise throws a domain error, and the UI offers deactivation instead. |

Business rules:
- `Name` is required, at most 100 characters, and unique (case-insensitive).
- `StoryPoints` is an integer from 1 to 100.
- Changing `StoryPoints` **doesn't change** existing entries, because each entry keeps its own copy of the SP value. The UI shows this as a hint.

### 6.2 UI – activity list
- A table or card list showing: icon, name, description (truncated), a SP chip, status, sort order, and actions (Upravit, Deaktivovat or Aktivovat, Smazat).
- A "Nová činnost" button (`AddCircle` icon).
- A "Zobrazit neaktivní" switch.
- Optional: drag and drop reordering (`MudDropContainer`) that saves `SortOrder`. If that's too much effort, use up and down arrow buttons.

### 6.3 UI – create or edit dialog
- Název – text, required
- Popis – multiline, optional
- Body (SP) – `MudNumericField<int>` (1–100), with a star adornment
- Ikona – **icon picker**: a grid of about 30 preselected Material icons related to household chores (cleaning, kitchen, laundry, garden, pets, shopping, repair, children, car and so on), with a live preview
- Pořadí – a number
- Aktivní – a switch

### 6.4 Icon catalogue (`Ui/ActivityIcons.cs`)
- A static dictionary that maps a key (stored in the DB) to an `Icons.Material.Filled.*` SVG string.
- Use a fallback icon (`Icons.Material.Filled.TaskAlt`) when the stored key is unknown or empty.

## Deliverables
- `ActivityService` with unit tests.
- The admin activities page with the icon picker.

## Acceptance criteria
- [x] The admin can create, edit, reorder, deactivate and reactivate activities.
- [x] Deleting an activity that has entries is refused with a Czech message that offers deactivation. (In the list the delete button is disabled for such an activity, and the service refuses it anyway.)
- [x] Changing SP doesn't change existing entries or the weekly totals already logged. (Checked by a test and in the database: an activity changed from 3 to 5 SP kept its entry at 3 SP.)
- [x] Inactive activities don't appear in the record-activity dropdown. (`GetActiveForSelectionAsync` leaves them out. The dropdown page itself comes in Step 08.)

The page was also checked end to end in a real browser (headless Edge, 15 steps), on a desktop and a phone screen.

## Implementation notes (where the result differs from the plan)

- **Reordering uses up/down arrows, not drag and drop.** Arrows work with a finger and with the keyboard, and the plan allowed it. A move swaps the activity with its neighbour *in the list the admin sees* (so a hidden inactive activity in between is skipped) and renumbers the whole list 10, 20, 30... That also settles activities that share a sort order. *Pořadí* can still be typed in the dialog. A new activity gets the next free number, so it lands at the end.
- **Who may call.** A new `AdminGuard` checks against the database that the caller is an active admin (Steps 07 and 10 will reuse it). Only `GetActiveForSelectionAsync`, for the dropdown, is open to every signed-in user, and it still refuses deactivated users.
- **Names are unique ignoring case** and compared in Czech rules (`Vysávání` = `VYSÁVÁNÍ`, but `Praní` and `Prani` are different words). The check runs in memory so it behaves the same in every database. The unique index remains as the safety net for two admins saving at the same moment.
- **Delete.** A delete is only possible without entries. The button is disabled otherwise (tooltip: *Má záznamy, nelze smazat. Deaktivujte ji.*), the list shows how many entries an activity has, and the service refuses with *Činnost „X“ už má záznamy (N), proto ji nelze smazat. Deaktivujte ji místo toho.*
- **Icons.** 33 icons with Czech labels. The service accepts only keys from the catalogue. A stored key that is later removed from the catalogue shows the general icon. The picker is made of real buttons with labels and `aria-pressed`, so it works by touch, mouse and keyboard, and it shows a live preview.
- **Changes run one at a time.** A fast double tap on an arrow used to be processed against the same old list, so one move was lost. The page now waits for the previous change and its refresh.
- **The list refreshes before the confirmation appears** (on this page and on the users page), so the message and the list always agree.
- **No protection against two admins editing the same activity at once yet.** Step 10 adds a row version for that.

### Found by the browser test and fixed
- After a failed save the keyboard focus was lost, so Escape no longer closed the dialog. The save button was disabled while saving, and a disabled button can't hold focus. The button now stays enabled and a repeated click is ignored in code. **The same fix was applied to the Step 05 dialogs.**
- The double-tap race on the arrows (see above).
- The "created" message appeared before the list had refreshed.
