# Step 11 – Responsive Polish, UX and Accessibility

## Goal
Make the app comfortable to use on phones, laptops and desktops. Handle errors gracefully
and meet basic accessibility standards.

## Tasks

### 11.1 Responsive review
Test at these widths: 360 px (small Android), 390 px (iPhone), 768 px (tablet), 1366 px (laptop) and 1920 px (desktop).
- Admin tables switch to card lists below `Sm` (`MudTable Breakpoint="Breakpoint.Sm"` or custom cards).
- Dialogs go full screen on phones (`DialogOptions.FullScreen` when `< Sm`).
- Touch targets are at least 44 × 44 px.
- No horizontal scrolling on any page.
- Inputs use a font size of at least 16 px, so iOS doesn't zoom into them.

### 11.2 "Add to home screen" (PWA-lite)
- `manifest.webmanifest` with `name` and `short_name` set to "Home improvements", the blue `theme_color` (`#1565C0`), icons (192/512) and `display: standalone`.
- `<meta name="theme-color">` and Apple touch icons.
- No offline mode: Blazor Server needs a live connection. A service worker is **not** planned.

### 11.3 Blazor Server connection UX
- Customise the reconnect UI (`components-reconnect-modal`) with Czech texts and the blue style: "Spojení se serverem bylo přerušeno. Obnovuji…"
- On phones that wake from sleep, reconnect automatically and reload the page if the circuit was lost. This is the default behaviour in .NET 9 and later; make sure it's enabled.

### 11.4 Error handling
- A global `ErrorBoundary` in `MainLayout` with a friendly Czech message and a "Načíst znovu" button.
- Services throw a `DomainException` with a Czech message. Components catch it and show a `Snackbar` with `Severity.Error`.
- `/Error` page in production. Never show stack traces to users.
- Structured logging (`ILogger`) to the console and to a rolling file (Serilog, optional).

### 11.5 Loading states
- `MudProgressCircular` or skeletons (`MudSkeleton`) while data loads.
- Disable buttons while an operation is running.

### 11.6 Accessibility
- Every icon-only button has an `aria-label` or `Title` (tooltip) in Czech.
- Colour isn't the only signal of status: progress bars also show a text label and an icon.
- Contrast meets WCAG AA. Check the blue palette, including white text on `#1565C0`.
- Forms have labels, and validation messages are linked to their fields.
- The app can be fully operated with the keyboard on desktop.

### 11.7 Security hardening
- HTTPS is required in every environment: `UseHttpsRedirection()` everywhere, and HSTS in production. Development uses the `dotnet dev-certs` certificate, and production uses Let's Encrypt (Step 13).
- Identity cookie: `SecurePolicy = Always`, `SameSite = Lax`.
- Antiforgery is on (the default in Blazor Web App).
- Security headers: `X-Content-Type-Options`, `Referrer-Policy`, a basic `Content-Security-Policy` that is compatible with MudBlazor.
- Rate limiting on the login endpoint (`AddRateLimiter`, fixed window).

## Deliverables
- A polished UI across devices.
- The manifest and icons.
- Error handling and the security headers.

## Acceptance criteria
- [x] Every page passes a manual review at the five widths listed above.
- [x] The app can be added to a phone's home screen and opens in standalone mode with a blue status bar.
- [x] Losing the network shows the Czech reconnect dialog, and the app recovers afterwards.
- [ ] A Lighthouse accessibility score of at least 90 on the overview and record pages. (Not measured yet: to be checked by hand in Edge or Chrome DevTools.)

## Implementation notes
- **Already in place from earlier steps**: tables become cards on phones, `aria-label`s on icon buttons, loading spinners, double-submit guards, `/Error` page, HTTPS redirection + HSTS (production), cookie `Secure`/`SameSite=Lax`, antiforgery, `viewport-fit=cover` and `theme-color`.
- **New**: Czech reconnect dialog texts; `ErrorBoundary` in `MainLayout` ("Něco se pokazilo" + "Načíst znovu"); `manifest.webmanifest` (standalone, `#1565C0`, 192/512/maskable icons) plus Apple meta tags; security headers (`X-Content-Type-Options`, `Referrer-Policy`, `X-Frame-Options`, `Permissions-Policy`, CSP) in `Security/SecurityHeaders.cs`; login rate limiting (20 POSTs a minute per address, on top of the account lockout) in `Security/LoginRateLimiting.cs`; phone CSS: buttons and icon buttons at least 44 px, inputs at least 16 px, the number field's +/- spinners hidden on phones.
- **CSP**: scripts only from the site itself; the inline import map of Blazor gets a per-request nonce (`<ImportMap nonce=…>`). Styles allow `'unsafe-inline'` because MudBlazor sets inline styles. Fonts come from Google Fonts (allowed explicitly).
- **Deviation**: dialogs are not full screen on phones; they already fit the screen width at 360 px with comfortable margins.
- **Not done**: Serilog rolling file (optional in the plan; console logging is enough for now, revisit in Step 13).
- Verified in Edge at 360, 390, 768, 1366 and 1920 px: no horizontal scroll on all 8 pages, touch targets and font sizes on phones, no CSP violations in the browser console, the Czech reconnect dialog, the app works again after the connection was cut.
