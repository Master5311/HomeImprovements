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
| Info | `#0288D1` | `#4FC3F7` |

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
- [ ] The app uses the blue theme throughout.
- [ ] On a 360 px wide screen, the drawer is hidden behind a hamburger button and the bottom navigation is visible.
- [ ] On desktop, the drawer is permanently visible.
- [ ] Admin menu items are visible only to admins.
- [ ] Every menu item has an icon and a Czech label.
