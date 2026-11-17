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
- [ ] The admin can create, edit, reorder, deactivate and reactivate activities.
- [ ] Deleting an activity that has entries is refused with a Czech message that offers deactivation.
- [ ] Changing SP doesn't change existing entries or the weekly totals already logged.
- [ ] Inactive activities don't appear in the record-activity dropdown.
