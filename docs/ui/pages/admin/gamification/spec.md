# Gamification (`/admin/gamification`) — page spec

> **D15 (DEC-216, owner 2026-10-12):** «Досягнення» is a personal screen: Меню → Моє → Досягнення — a streak of weeks (a number + 12 bars) and a 3×N grid of 64px badges (earned — a tinted circle with a `take` outline; not earned — dashed, muted 45%). The streak is a Gamification Task. **Not yet in code.**
> **D20 (DEC-247, DEC-248, owner 2026-10-12):** the leaderboard is removed; the owner configures rules «за що → що» (attendances · a plan · a streak → a free class · a discount · a badge); a teacher without a studio is an owner too.

| field | value |
|---|---|
| **Route** | `/admin/gamification` — «Нагороди»: the owner's reward rules (D52-X45). Behind `Release.Gamification.OwnerRules`; with the flag off it stays a redirect to «Навчання» |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Admin/Gamification/GamificationPage.razor` |
| **Entry** | Меню → Простір → Усе про простір → Люди → «Нагороди», a row after «Ведучі» (never a tile, D52-N18) — D52-X45 |
| **Layout** | the standard shell: the space chip (its logo, or its initials when there is none, D52-P7, #13789), the title «Нагороди», the tab line «Правила · за що → що», rows of 60 px with a switch |
| **Auth** | auth (gate); a studio's rules for a tenant claim, a practitioner's own otherwise |
| **Archetype** | list with a side sheet — boards `RewardRules` (390), `RewardRuleNew`, `RewardRuleNewBadge`, `RewardRuleEdit`, `RewardRuleNewDiscount`, `RewardRuleEditDiscount` (sheets) and `DeskRewardRuleNew`, `DeskRewardRuleNewDiscount` (the 1440 panel) |
| **Canon** | the boards above and `docs/ui/redesign/decisions-D52-owner-chat.md` (D52-X45); [`../../me/feed/spec.md`](../../me/feed/spec.md) → «Навчання» for what a student earns |
| **Status** | **Layers 1–2 of #6274:** the list, the empty state, the entry row, the sheet of a new rule (what it counts: a finished plan · visits · weeks in a row; what it gives: points or a badge, with its sign and description), the sheet of an existing rule (the count, the points and the badge change; what it counts and gives do not), the switch (turns a rule off), the line «Видано за <місяць> · N». The student's «Нагороди» in «Навчання» is layer 3. A free class is made by the domain and is not on these boards. **The discount (#13818, DEC-455):** the third choice «Знижка» for a studio only — a teacher without a studio does not see it; one field «Знижка, %» (1–100, 10 at first) and the note on where it applies; an existing rule changes its percent, and what was given stays. |

## What this route is

The owner's answer to «за що → що»: one row per rule — the trigger («За 10 відвідувань», «За будь-який план», «4 тижні поспіль») and the reward in green («→ 50 балів», «→ значок «Випускник»»). A rule that is off is drawn with its switch off; a rule is never deleted and a deactivated one is not edited (DEC-369). «Кожен учень бачить лише свої нагороди.» The line «Видано за <місяць> · N» counts what the owner's rules gave in the calendar month (UTC): the badges and free classes granted by those rules plus their points awards (a ledger entry whose source names the rule); a withdrawal's reversal is not counted.

With the flag off the route is the redirect it was (#2506, #6573): the history of what a person has earned is in «Навчання» (the streak, the rewards and the badges, #7358).

## Dropped, on purpose and on the record

- **The per-client achievement history.** The screen's one genuine capability — *"show me everything **this client** has earned"* — has **no home right now**. It belongs on the client's own **CRM card**, and is recorded here to be picked up when `/admin/crm` folds (#2473), rather than quietly lost. What a fold costs is exactly the thing that gets forgotten.
- **The «Розблоковано» (unlocked yes/no) column.** Not a loss — a **defect removed**. `UnlockAchievementHandler` creates the `Achievement` aggregate and unlocks it in the **same transaction** (`Achievement.Create` → `Unlock` → `SaveChanges`), so a **locked achievement can never be persisted**. The column could only ever read «Так» — every row, every tenant, forever. It is not carried over.

## Verified before folding (the sitemap's ⚠, and this spec's own open question — both resolved)

This spec previously carried an unresolved question, mirroring `docs/ui/sitemap.md`'s flag on the route: *"verify vs deprecated Щаблі / numeric-leaderboard decisions"* — is the achievement model this page renders current, or superseded? Answered before building, and it does **not** block the fold:

- **RES-007 («Trust ≠ Mastery») removed Щаблі — the *trust tiers*** — along with the public trust badge (decision-log, M7). That is the **Trust ledger**: a different module, a different concept from a client's studio achievements. The two share no code and no aggregate. Client gamification remains a live, documented framework (`docs/domain/gamification.md`) wired to real triggers (`GamificationTriggerService`, fired from the booking and attendance endpoints) — not a superseded model.
- **This screen never rendered a leaderboard.** `GetLeaderboardQuery` exists in the module, but its only consumer is an HTTP endpoint (`GamificationPointsEndpoints`). No ranking surface is carried into the feed by this fold.
- page-canon §6 lists `/admin/gamification` among the 13 list routes to fold (owner ruling, 2026-07-11) — **after** those trust decisions were taken.

## Discrepancies / backlog

- The switch of a rule that is off cannot be turned on again: the domain has `Deactivate` and no reactivate (DEC-369). Asked of the owner on #6274; until it is answered the switch is one-way.
- Anything about what a student sees of their own rewards belongs in [`pages/me/feed/spec.md`](../../me/feed/spec.md).
