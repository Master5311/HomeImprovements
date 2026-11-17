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
- [ ] The admin can create a user, who can then sign in.
- [ ] The admin can reset a user's password, and the user can sign in with the new one.
- [ ] A deactivated user can't sign in, and their existing session ends within about a minute.
- [ ] The last active admin can't be deactivated or demoted.
- [ ] Non-admins get Access Denied at `/admin/uzivatele`.
