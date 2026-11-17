# Step 09 – Weekly Overview

## Goal
The home page (`/`) shows every signed-in user the **progress of each active family member
in the current week** compared with the weekly limit.

## Tasks

### 9.1 Week calculation (`Services/WeekCalculator.cs`)
> **Already done in Step 08**, including its unit tests (daylight saving weeks, ISO year boundary, half-open boundaries). This step only uses it. The year of the ISO week is called `IsoYear` in `WeekRange`.

- Input: any instant (UTC) and the time zone (`Europe/Prague`).
- Output: a `WeekRange` with `StartLocal` (Monday 00:00), `EndLocal` (next Monday 00:00), `StartUtc`, `EndUtc`, `IsoWeekNumber` and `Year`.
- Use `TimeZoneInfo.FindSystemTimeZoneById("Europe/Prague")`. .NET 6+ supports IANA IDs on Windows through ICU.
- The range is **half-open**: `[StartUtc, EndUtc)`.
- Methods: `GetWeek(DateTimeOffset utcNow)`, `GetWeek(int isoYear, int isoWeek)`, `Previous(WeekRange)`, `Next(WeekRange)`.
- Unit tests must cover: DST transitions (last Sunday of March and of October), the year boundary (ISO week 1 and weeks 52/53), and entries exactly at the boundaries.

### 9.2 Service (`Services/OverviewService.cs`)
`GetWeeklyOverviewAsync(WeekRange week)` returns:
```
WeeklyOverview
  Week: WeekRange
  Limit: int                       // from SettingsService
  Members: List<MemberProgress>    // ordered by Points desc, then DisplayName
    UserId, DisplayName, Initials
    Points: int                    // SUM(StoryPoints) in range
    Percent: int                   // Points * 100 / Limit (may exceed 100)
    Remaining: int                 // max(0, Limit - Points)
    Status: NotStarted | InProgress | AlmostDone (≥ 75 %) | Done (≥ 100 %)
    CompletionCount: int
    TopActivities: List<(ActivityName, Icon, Count, Points)>   // for the detail view
  FamilyTotal: int
```
- Use one grouped SQL query (`GROUP BY UserId`) for the range, then left-join it with active users so members with 0 SP still appear.
- Users who are inactive now but have entries in that week: hide them from the current week, but show them in history (a decision that can be revisited).

### 9.3 UI
```
┌──────────────────────────────────────────────────────┐
│ 📊 Přehled            ◀  Týden 47 (17. 11. – 23. 11.) ▶ │
├──────────────────────────────────────────────────────┤
│ Limit: 20 SP / týden        Rodina celkem: 54 SP      │
├──────────────────────────────────────────────────────┤
│ (JN) Jana        ▓▓▓▓▓▓▓▓▓▓▓▓ 24 / 20 SP  ✅ Splněno   │
│ (PK) Petr        ▓▓▓▓▓▓▓▓░░░░ 15 / 20 SP  zbývá 5     │
│ (EK) Ema         ▓▓▓░░░░░░░░░  6 / 20 SP  zbývá 14    │
│ (TK) Tomáš       ░░░░░░░░░░░░  0 / 20 SP  ⏳          │
├──────────────────────────────────────────────────────┤
│              [ ✚ Zaznamenat činnost ]                 │
└──────────────────────────────────────────────────────┘
```
- One `MudCard` (phone) or `MudPaper` row (desktop) per member, with:
  - `UserAvatar` and the display name. The current user is highlighted ("Ty" chip, blue border).
  - A `MudProgressLinear` with height 12 and rounded ends, capped at 100 % visually. When points exceed the limit, show the overflow in the label (e.g. "24 / 20 SP (120 %)").
  - Colour by status: Primary blue (in progress), Warning (≥ 75 %), Success green with a `EmojiEvents` trophy icon (≥ 100 %), Grey (0).
  - Clicking or tapping a member expands the detail with that week's activity breakdown (icon, name, ×count, SP).
- Week navigation: `ChevronLeft` and `ChevronRight` buttons plus a "Tento týden" button. The URL reflects the selected week (`/?rok=2026&tyden=46`), so a week can be bookmarked. Navigating into the future is disabled.
- A family summary chip shows the total SP and the number of members who have reached the limit.
- On desktop, an optional `MudChart` donut or bar chart shows each member's share. On phones it's hidden.

### 9.4 Refreshing
- Data loads when the page is opened and when the week changes.
- *Optional:* live updates through a singleton `CompletionNotifier` (an in-process event). When any user records an activity, open overview pages call `StateHasChanged` after reloading. This is cheap in Blazor Server because all circuits run in one process.

## Deliverables
- `WeekCalculator` with thorough unit tests.
- `OverviewService` with integration tests.
- The overview page with week navigation.

## Acceptance criteria
- [x] Every active user appears, including those with 0 SP.
- [x] Totals equal the sum of `StoryPoints` of entries in `[Monday 00:00, next Monday 00:00)` Prague time.
- [x] An entry recorded on Sunday at 23:59 local time counts in that week, and one at Monday 00:00 counts in the next. *(Checked with entries at exactly 22:59:59 UTC and 23:00:00 UTC, in unit tests and in the browser.)*
- [x] The limit shown equals the admin setting. *(It also follows a change by the admin at once, on the open page.)*
- [x] The layout is readable on a 360 px phone and uses the space well on desktop. *(Two columns on desktop, one column on a phone.)*

Also checked end to end in a real browser (headless Edge, 24 steps, with several people at once): the current and the previous week, boundary entries, bookmarked and broken addresses, the live updates, and the phone layout.

## Implementation notes (where the result differs from the plan)

- **Who is listed.** In the *current* week every active member is listed (also with 0 SP) and a deactivated member never. In a *finished* week an active member is listed if they existed by then (account created before the week ended) or have entries, and a deactivated member is listed if they have entries. So a member who joined this week doesn't appear with a pointless "0 SP" in earlier weeks, and nobody's points ever disappear. The family total is the sum of the members that are shown.
- **Percentages are rounded down**, so a member never reads 100 % before reaching the limit (199 of 200 is 99 %). The statuses are decided with exact whole-number arithmetic (75 % is `points × 4 ≥ limit × 3`), not from the rounded value.
- **The live update (9.4) was built**, although it was optional. `OverviewNotifier` is a small singleton event. Recording an entry, changing the limit, and creating, renaming or (de)activating a member tell it, and every open overview reloads by itself. A card that was opened stays open. A page that was just closed can't break whoever saved. **Step 10 must call it too** (undo, admin edits).
- **No donut chart.** It was optional. The cards in two columns on a desktop already use the space, and a chart would need its own colours and labels for accessibility.
- **The address is read as text.** Blazor throws on `?tyden=abc` even for an optional number, which crashed the page (found by the browser test). `?rok=…&tyden=…` is now parsed by hand (`WeekAddress`). Anything that is not a real, current or past week, such as `tyden=99`, `rok=0` or a future week, shows the current week and replaces the address with a clean `/`.
- **"Další týden" and "Tento týden" use `aria-disabled`, not `disabled`,** at the current week, so the keyboard focus isn't lost when the click itself turns them off. They look off and do nothing. On a phone "Tento týden" is only an icon (its name stays for screen readers).
- **Status is never only a colour:** a text ("Splněno", "zbývá 5 SP") with an icon goes with the bar colour (green, amber, blue, grey).
- **The week title** is "Týden 47", with the ISO year added when it isn't the current one ("Týden 46 / 2025"). The dates are "16. 11. – 22. 11. 2026", or with both years across New Year.
- **The admin appears as a member too.** Every active account is a family member for the overview. If the admin account is a technical one that doesn't take part, it would show with 0 SP. See the open question in the overview.
