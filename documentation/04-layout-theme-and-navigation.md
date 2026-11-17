# Step 04 – Layout, Blue Theme and Navigation

## Goal
A consistent, responsive app shell with a blue MudBlazor theme, icons and a navigation
menu that adapts to the user's role and screen size.

## Tasks

### 4.1 Theme (`Theme/AppTheme.cs`)
Define a `MudTheme` with a blue palette:

| Token | Light | Dark (optional) |
|-------|-------|-----------------|
| Primary | `#1565C0` (Blue 800) | `#90CAF9` |
| Secondary | `#42A5F5` (Blue 400) | `#64B5F6` |
| Tertiary | `#0D47A1` (Blue 900) | `#1E88E5` |
| AppbarBackground | `#1565C0` | `#0D2A4D` |
| Background | `#F5F8FC` | `#0B1622` |
| Surface | `#FFFFFF` | `#132235` |
| Success (limit reached) | `#2E7D32` | `#66BB6A` |
| Warning (close to limit) | `#F9A825` | `#FFD54F` |
| Info | `#0277BD` *(was `#0288D1`, too little contrast with white text)* | `#4FC3F7` |

- Typography: Roboto, with a base size readable on phones (≥ 16 px for inputs to avoid iOS zoom).
- Rounded corners: `DefaultBorderRadius = 8px`.
- Optional dark mode: follow the system setting (`MudThemeProvider.GetSystemDarkModeAsync`) and offer a toggle in the app bar. The choice is stored in `localStorage`.

### 4.2 MainLayout
- `MudLayout` with:
  - **MudAppBar** (blue): a hamburger button (on mobile), the app name **"Home improvements"** (decided: English, unlike the rest of the UI), and on the right the user's display name with an avatar showing their initials and a menu (Můj účet, Odhlásit).
  - **MudDrawer**: `DrawerVariant.Responsive`. It stays open on desktop and becomes an overlay on phones.
  - **MudMainContent** with a `MudContainer MaxWidth="MaxWidth.Large"`.
- Use `MudBreakpointProvider` to change the layout below `Breakpoint.Sm`.

### 4.3 Navigation menu (`NavMenu.razor`) with icons
| Item (CZ) | Icon | Visible to |
|-----------|------|-----------|
| Přehled | `Icons.Material.Filled.Dashboard` | all |
| Zaznamenat činnost | `Icons.Material.Filled.AddTask` | all |
| Moje historie | `Icons.Material.Filled.History` | all |
| **Administrace** (group) | `Icons.Material.Filled.AdminPanelSettings` | Admin |
| └ Uživatelé | `Icons.Material.Filled.People` | Admin |
| └ Činnosti | `Icons.Material.Filled.ListAlt` | Admin |
| └ Záznamy | `Icons.Material.Filled.EditNote` | Admin |
| └ Nastavení | `Icons.Material.Filled.Settings` | Admin |
| Odhlásit | `Icons.Material.Filled.Logout` | all |

- Use `<AuthorizeView Roles="Admin">` for the admin group.

### 4.4 Mobile bottom navigation
- On phones (`< Sm`), show a fixed bottom bar with three large icon buttons (Přehled, **+ Zaznamenat** as the most prominent, Historie), so the main actions can be reached with one thumb.

### 4.5 Shared components
- `PageHeader` – a title with an icon and an optional actions slot.
- `UserAvatar` – a circle with the user's initials and a colour derived from the user ID (shades of blue).
- `StoryPointsChip` – a `MudChip` showing "5 SP" with a star icon (`Icons.Material.Filled.Star`).
- `ConfirmDialog` – a reusable Czech confirmation dialog.
- `EmptyState` – an icon plus a message for empty lists.

### 4.6 Branding
- App icon or favicon (house + wrench) in blue, as `favicon.ico`, `icon-192.png` and `icon-512.png`.
- Page `<PageTitle>` texts: a Czech page name followed by the app name, e.g. "Přehled – Home improvements".
- The app name "Home improvements" also appears on the login page and in the web manifest (Step 11).

## Deliverables
- Themed layout, menu, bottom navigation and shared components.
- Placeholder pages for every route in the sitemap.

## Acceptance criteria
- [x] The app uses the blue theme throughout.
- [x] On a phone, the drawer is hidden and the bottom navigation is visible. The hamburger button opens the menu, and tapping an entry closes it again. *(Checked in a real browser in Step 05, which also checked that the dark-mode choice survives a reload.)*
- [x] On desktop, the drawer is permanently visible.
- [x] Admin menu items are visible only to admins. A member who opens an admin URL lands on *Přístup odepřen*.
- [x] Every menu item has an icon and a Czech label.

## Implementation notes (where the result differs from the plan)

**Where things are:** the theme is `Theme/AppTheme.cs`. The shell is `Components/Layout/` (`MainLayout`, `NavMenu`, `BottomNav`). The shared components are in `Components/Shared/`, the admin placeholders in `Components/Admin/` (its `_Imports.razor` requires the admin policy for everything in the folder), and the other placeholders in `Components/Pages/`. Initials, avatar colour and the Czech plural of "story point" are in `Ui/`.

**Static pages.** The login and account pages are server-rendered without a live connection, so on them the hamburger button and the dark-mode switch are left out. Links, the logout form and the bottom bar still work. On those pages the desktop menu is visible, and on a phone the menu is hidden and the bottom bar is the navigation (an admin on a phone reaches the admin pages from the overview, where the hamburger works).

**Menu and drawer.** The drawer is a MudBlazor *responsive* drawer. Its hiding below 960 px is done by MudBlazor's CSS, so a phone never sees an open drawer while the page loads. The *Administrace* group is always expanded, which works on static pages and saves a tap. *Odhlásit* is both in the menu and as an icon in the app bar. It is a form (POST with an antiforgery token), not a link.

**Dark mode.** The first paint is always light. After the connection is up, the saved choice (`localStorage`, key `hi-theme`) or the device setting is applied, so a dark-mode user may see a brief light flash. The switch is in the app bar and works only on interactive pages.

**Contrast.** Light blue as a text colour is too faint on white, so muted text uses a neutral grey (`.hi-muted`) and not MudBlazor's "secondary" colour. Text on the secondary, warning and (dark) tertiary colours is dark. A test (`ThemeContrastTests`) checks every text and background pair of both palettes against WCAG AA (4.5:1).

**Phones.** The bottom bar honours the notch and the home indicator (`viewport-fit=cover`). Notifications (bottom centre) are lifted above the bar and the page content has room below it. After a menu entry is tapped on a phone the menu closes by itself (`MainLayout` listens to navigation and asks MudBlazor whether the screen is narrower than 960 px).

**Icons.** `wwwroot/favicon.svg` (a house with a check mark) is the master. `favicon.png`, `icon-192.png`, `icon-512.png`, `icon-maskable-512.png` and `apple-touch-icon.png` were generated from the same shapes. The web manifest that uses them comes in Step 11.

**Placeholders.** Every route of the sitemap exists. The pages that aren't built yet say "Připravujeme" and name their step.
