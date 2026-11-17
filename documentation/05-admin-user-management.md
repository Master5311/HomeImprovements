# Step 05 – Admin: User Management

## Goal
An admin can manage family member accounts: list, create, edit, set or remove the admin
role, reset passwords, and deactivate or reactivate accounts.

Route: `/admin/uzivatele` – policy `AdminOnly`.

## Tasks

### 5.1 Service (`Services/UserAdminService.cs`)
Uses `UserManager<ApplicationUser>` and `RoleManager<IdentityRole>`.

| Method | Behaviour |
|--------|-----------|
| `GetUsersAsync()` | Returns all users with DisplayName, Email, IsAdmin, IsActive, CreatedAtUtc and LastCompletionUtc |
| `CreateUserAsync(dto)` | Creates the user with the e-mail address as the user name, the display name, an initial password and an optional admin flag |
| `UpdateUserAsync(dto)` | Updates the display name, the e-mail address (and user name) and the admin flag |
| `ResetPasswordAsync(userId, newPassword)` | Generates a reset token and resets the password |
| `SetActiveAsync(userId, bool)` | Sets `IsActive` and `LockoutEnd`, and updates the security stamp |

Business rules:
- The admin **can't deactivate themselves** or remove their own admin role.
- There must always be **at least one active admin**. The service refuses any operation that would remove the last one.
- E-mail addresses (user names) are unique. Show a Czech error if one is already taken.
- Users are **never physically deleted**, so their completion history is kept. Deactivation is the "delete".

### 5.2 UI – user list
- `MudTable` (desktop) or `MudCard` list (phone) with these columns:
  avatar + display name, e-mail, role (an "Admin" chip with the `Shield` icon), status (Aktivní or Neaktivní chip), the date of the last entry, and actions.
- Actions as icon buttons with tooltips:
  - `Edit` – Upravit
  - `LockReset` – Resetovat heslo
  - `PersonOff` / `PersonAdd` – Deaktivovat / Aktivovat
- Search box (name or e-mail) and a "Zobrazit neaktivní" switch.
- A "Nový uživatel" button (`PersonAddAlt1` icon).

### 5.3 UI – dialogs
- **New or edit user dialog** (`MudDialog` + `MudForm`):
  - Jméno (display name) – required, max 100
  - E-mail – required, valid e-mail format
  - Heslo + Potvrzení hesla – only when creating
  - Administrátor – switch
- **Reset password dialog**: a new password with confirmation, plus an optional "Vygenerovat" button that generates a random readable password and shows it once so it can be copied.
- **Deactivate confirmation**: "Opravdu deaktivovat uživatele X? Uživatel se nebude moci přihlásit, jeho historie zůstane zachována."
- Report every success or failure with a `Snackbar` in Czech.

### 5.4 Validation
- Client side: MudForm validation using FluentValidation or DataAnnotations (Czech messages).
- Server side: show the Identity errors returned by `CzechIdentityErrorDescriber`.

## Deliverables
- `UserAdminService` with unit tests for the business rules.
- An admin users page with dialogs.

## Acceptance criteria
- [x] The admin can create a user, who can then sign in.
- [x] The admin can reset a user's password, and the user can sign in with the new one.
- [x] A deactivated user can't sign in, and their existing session ends within about a minute.
- [x] The last active admin can't be deactivated or demoted.
- [x] Non-admins get Access Denied at `/admin/uzivatele`.

All of this was also checked end to end in a real browser (headless Edge, 25 steps): create with a generated password, duplicate e-mail, validation, search, rename, reset password, the member signing in, deactivation (with the member's open page being sent to the login page), reactivation, the phone layout and logout.

## Implementation notes (where the result differs from the plan)

- **Who may call.** Every service method checks, **against the database**, that the caller is an active admin. The "admin" claim in the cookie isn't trusted, so a demoted or deactivated admin with an old cookie can't do anything. Without a signed-in user the methods throw `UnauthorizedAccessException`. Rule violations throw `DomainException` with a Czech message that the UI shows as it is.
- **The "last admin" rule.** Because the caller must be an active admin and can't demote or deactivate themselves, there is always at least one other active admin. The explicit check (`EnsureAnotherActiveAdminAsync`) stays as a second line of defence. The visible effect: the only admin can neither be deactivated nor demoted.
- **One scope per call.** The service creates a fresh DI scope (and so a fresh `UserManager` and DbContext) for every operation. A Blazor circuit lives for a long time, and a long-lived DbContext would show stale data.
- **Sessions end on every role or password change.** Promoting or demoting, resetting a password and (de)activating all update the security stamp, so the affected user's open sessions end within about a minute and the next sign-in has the right role. Changing your own e-mail does this too (the dialog warns about it).
- **Password reset also unlocks.** An active user who was locked out by wrong passwords gets unlocked. A deactivated user stays locked.
- **The e-mail address is the sign-in name**, so changing it changes both. Comparison ignores case. A taken address gives *E-mail „x“ už používá jiný uživatel.*
- **Password handling in the UI.** The client checks only "required" and "the two fields match". The real policy is checked on the server, and its Czech message is shown in the dialog. *Vygenerovat heslo* creates 12 characters without easily confused ones (0/O, 1/l/I) and shows them. After a reset the dialog stays open and shows the password once, with a copy button. Focus moves to *Zavřít*.
- **Creating a user** also offers *Vygenerovat heslo*, which the plan had only for the reset.
- **List.** Czech alphabetical order (Č after C). The search ignores case and diacritics (*novakova* finds *Nováková*). The last-entry date is shown in the household's time zone. The data loads only once the page is live, so there is no second query during the server pre-render.
- **Table and cards.** Both are in the page, and CSS shows the table from 600 px and the cards below.
- **Dialogs close with Escape** (a keyboard accessibility fix that the browser test found). The same goes for the shared confirm dialog.

### Found by the browser test and fixed in the app
- Escape did not close dialogs.
- After tapping a menu entry on a phone the menu stayed open over the page. It now closes below 960 px and stays as it is on desktop.
- An empty e-mail field said "Zadejte platný e-mail." instead of "Zadejte e-mail."
- Notifications appeared top right and covered the *Nový uživatel* button. They are now at the bottom centre (above the bottom bar on phones).
- In the reset dialog, keyboard focus was lost when the focused button was replaced.
- *(Found in Step 08 and fixed here too.)* The search "ignoring diacritics" ignored only á, é, í, ý, ú and ů, because in the Czech collation ř, č, š and ž count as separate letters. All searches now go through `TextSearch`.
- *(Found in Step 06 and fixed here too.)* After a failed save, focus was lost because the save button was disabled while saving, so Escape stopped working. The button now stays enabled and a repeated click is ignored in code.
