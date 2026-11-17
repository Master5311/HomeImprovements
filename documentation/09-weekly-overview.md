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
- [ ] Every active user appears, including those with 0 SP.
- [ ] Totals equal the sum of `StoryPoints` of entries in `[Monday 00:00, next Monday 00:00)` Prague time.
- [ ] An entry recorded on Sunday at 23:59 local time counts in that week, and one at Monday 00:00 counts in the next.
- [ ] The limit shown equals the admin setting.
- [ ] The layout is readable on a 360 px phone and uses the space well on desktop.
