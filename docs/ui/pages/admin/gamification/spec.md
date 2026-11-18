# Gamification (`/admin/gamification`) — page spec

> **D15 (DEC-216, owner 2026-10-12):** «Досягнення» is a personal screen: Меню → Моє → Досягнення — a streak of weeks (a number + 12 bars) and a 3×N grid of 64px badges (earned — a tinted circle with a `take` outline; not earned — dashed, muted 45%). The streak is a Gamification Task. **Not yet in code.**
> **D20 (DEC-247, DEC-248, owner 2026-10-12):** the leaderboard is removed; the owner configures rules «за що → що» (attendances · a plan · a streak → a free class · a discount · a badge); a teacher without a studio is an owner too.

| field | value |
|---|---|
| **Route** | `/admin/gamification` — **a redirect, not a screen** |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Admin/Gamification/GamificationPage.razor` (a redirect: `OnInitialized` → `/me/feed?group=enrollments`, «Навчання») |
| **Layout** | — (nothing renders; the redirect fires on init) |
| **Auth** | auth (gate) |
| **Archetype** | none — nothing renders; the history it once showed lives in «Навчання» |
| **Canon** | [`../../me/feed/spec.md`](../../me/feed/spec.md) → «Навчання» · page-canon §6 (*route → flow collapse*) |
| **Status** | **The «Досягнення» cell is retired (#6573, DEC-247, D20-A1):** its feed source, row, endpoint, role, ring id and the two module queries behind it are deleted; the history of what a person has earned is in «Навчання» (the streak, the rewards and the badges, #7358). This route is kept only as a redirect there. Retired as a screen earlier (#2506, epic #2473). |

## What this route is

**Nothing renders here.** `/admin/gamification` redirects to **«Навчання»** (`/me/feed?group=enrollments`), so an old link or bookmark lands where the achievement history now is. There is no studio-wide «who is progressing» list any more; one client's achievements are the CRM card's to carry when it needs them (the module query that served it was deleted with the cell — it comes back with that card).

## Dropped, on purpose and on the record

- **The per-client achievement history.** The screen's one genuine capability — *"show me everything **this client** has earned"* — has **no home right now**. It belongs on the client's own **CRM card**, and is recorded here to be picked up when `/admin/crm` folds (#2473), rather than quietly lost. What a fold costs is exactly the thing that gets forgotten.
- **The «Розблоковано» (unlocked yes/no) column.** Not a loss — a **defect removed**. `UnlockAchievementHandler` creates the `Achievement` aggregate and unlocks it in the **same transaction** (`Achievement.Create` → `Unlock` → `SaveChanges`), so a **locked achievement can never be persisted**. The column could only ever read «Так» — every row, every tenant, forever. It is not carried over.

## Verified before folding (the sitemap's ⚠, and this spec's own open question — both resolved)

This spec previously carried an unresolved question, mirroring `docs/ui/sitemap.md`'s flag on the route: *"verify vs deprecated Щаблі / numeric-leaderboard decisions"* — is the achievement model this page renders current, or superseded? Answered before building, and it does **not** block the fold:

- **RES-007 («Trust ≠ Mastery») removed Щаблі — the *trust tiers*** — along with the public trust badge (decision-log, M7). That is the **Trust ledger**: a different module, a different concept from a client's studio achievements. The two share no code and no aggregate. Client gamification remains a live, documented framework (`docs/domain/gamification.md`) wired to real triggers (`GamificationTriggerService`, fired from the booking and attendance endpoints) — not a superseded model.
- **This screen never rendered a leaderboard.** `GetLeaderboardQuery` exists in the module, but its only consumer is an HTTP endpoint (`GamificationPointsEndpoints`). No ranking surface is carried into the feed by this fold.
- page-canon §6 lists `/admin/gamification` among the 13 list routes to fold (owner ruling, 2026-07-11) — **after** those trust decisions were taken.

## Discrepancies / backlog

- None for this route: a redirect has no states, no empty case, no next-move of its own. Anything about the achievements surface belongs in [`pages/me/feed/spec.md`](../../me/feed/spec.md).
