# The detail-sheet family — spec

| field | value |
|---|---|
| **Members** | *Item-open:* `EventDetail` · `BookingDetail` · `ClientDetail` · `SlotDetail` · `WaitlistDetail` · `OrderDetail` · `MembershipDetail` · `PractitionerDetail` · `PaymentDetail` · `SpaceDetail` · `StudentDetail` · `CreditDetail` · `SessionInterestDetail`. *Create-form (§6b nested menu):* `RecordPaymentSheet` · `SendNotificationSheet` · `JoinWaitlistSheet` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/*Detail.razor` |
| **Canon** | [`../../component-canon.md`](../../component-canon.md) §6b — master-detail (item-open detail) · §6 (the feed-item row law) · §1 (danger + touch) |
| **Status** | spec-done (#2621) — **one spec for the family**, not one per member |

## Why this is one spec

The family grew with epic #2473: **each fold of an `/admin/*` list into a feed cell added its own detail sheet.** Eleven surfaces, **one law** — and until this spec, that law lived in the prose of the PRs that discovered it, one violation at a time.

That is precisely how it kept being re-broken. Writing eleven leaf specs would have produced eleven copies of the same text, which drift apart at the first change to the law. So: **the law is here, and each member is a row in the table below.**

## The law

1. **A detail sheet must not open a sheet.** It renders inside `FlowMasterDetail`'s detail pane — `position: fixed; z-index: 1`, **a new stacking context** — so a nested `.ev-sheet` with `z-index: 41` means *"41 within a layer that is itself below the dock"*: visible, dimmed, **unreachable**. No number escapes an ancestor. Inputs that need a step (a pay-timing choice, a cancel reason, a roster) live **in the sheet's own body** and the **dock confirms** (#2494, #2488).
2. **Actions live on the dock, never as an inline button row** (§6b). «Закрити»/«Назад» is present in **every** state — a morphed dock that replaced Стрічка·Календар·Профіль must never be a dead end.
3. **A destructive key is a `Danger` key, it asks for confirmation, and it does not wear the dismissal's glyph.** «Закрити» (leave this surface) and «Скасувати» (revoke a commitment) shared the `close` icon: *the same picture for "go away" and for an act with trust consequences.* **An icon that means both cannot warn about either**, and the Danger tint alone is not the differentiator canon allows — status is never conveyed by colour alone (#2491).
4. **The keys are the aggregate's rules, not the retired screen's habits.** Before offering an action, read the aggregate's `throw new InvalidOperationException(...)` guards and see which states **refuse** it. `Order.Cancel` refuses a `Pending` order; `Client.Inactivate` refuses a **Blocked** client and no-ops on an already-inactive one; `UpdateProfile`/`SetNote` refuse an **erased** client. A row that offers a refusal is the #2520 defect, and it has been shipped twice.
5. **An icon FlowIcon cannot draw is no icon at all.** `FlowIcon` resolves names in one place — the `@switch` in `FlowIcon.razor` — and the Solar registry behind it is *intentionally empty*. An unknown name renders an **empty `<svg>`**: the key keeps its label and silently loses its glyph. Enforced by `DockKeyIconGuardTests`.

## The members

| sheet | opens from | dock keys (beyond «Закрити») | the guard the keys respect |
|---|---|---|---|
| `EventDetail` | a feed/calendar event row | Записатися · Долучитись (full) · **Скасувати** *(Danger)* · **Перенести** (own confirmed future booking) · **Провести** (host, from `StartUtc`) | **Скасувати** is offered only while the booking-cancellation window is still OPEN — `Booking.Cancel` refuses anything past `StartUtc − window` (`booking.cancellation_window_expired`), so the key disappears **a window's length before the class starts**, not when it starts (#4344). This row said «booking-cancellation window» for a year and the key was gated on nothing at all: a rule named in one word is a rule nobody can check a diff against, which is why it is spelled out here in the same shape as `SlotDetail`'s row below. The sheet says why in its body rather than silently dropping the key. Conduct never offered **before the class begins** (#2488); **Перенести** shows only when the viewer holds a confirmed booking on a future slot — it is a move, not a destructive key (no Danger), and opens an in-body slot step, never a nested sheet (#2847) |
| `BookingDetail` | «Бронювання» | **Скасувати** *(Danger)* → asks the **reason only** | `Booking.Cancel` computes the deadline itself; the retired form made the operator type both sides of the check (#2536). That the AGGREGATE owns the deadline is why the operator no longer types it — it was never a licence for the SHEET to offer the key regardless: the same window gate as `EventDetail` applies here (#4344), using the `ClassStartUtc` this sheet already renders. When that value is **unknown** (null) the key stays — an unknown is not a closed window, and the domain still refuses and reports legibly — which is the one place these two sheets deliberately differ. **The studio is the booking's own** (#6294): the window and the cancel are that studio's, which on the Teacher facet may not be the viewer's. **A venue-less booking has no key** — no cancel path and no studio window exist for it (owner ruling on #6294 Q2) |
| `SlotDetail` | «Заняття» | Відкрити запис · **Прибрати з фіду / Додати у фід** · **Скасувати** *(Danger)* | slot status; **Скасувати** is offered only **before the class begins** — `ScheduleSlot.Cancel` refuses a started/past class (`schedule.slot_already_started`, #3230), the same freeze `UpdateTimeRange` and `EventDetail`'s Перенести respect. The edit form's «Скасувати подію» (`CreateSlotPage`) obeys the same guard. **#4471 (Feature #4401)** — an outlined, `--ouchre-ink` «Викладач недоступний» badge (`.spd-badge--unavailable`, same outlined-record-state family as `EventDetail`'s roster badges) renders when the assigned instructor has a conflicting personal-calendar busy block over this session (`IScheduleAdminClient.HasPractitionerUnavailableConflictAsync`, composing `GetPractitionerCalendarConflictsHandler.HandleForStudioAsync` tenant-scoped). Not a dock key — a read-only status, so it carries no guard beyond its own presence, and the render path never sees more than `StudioCalendarConflictDto`'s bare `Unavailable` flag (no Title, no reason, no personal-event content). **#5025 (TRC-ICAL-FEED-001, epic #4395)** — a quiet `Default` toggle key over `ScheduleSlot.IncludeInPublicFeed`, the per-session half of the public iCal feed (`IScheduleAdminClient.SetSlotIncludeInPublicFeedAsync` → `SetSlotIncludeInPublicFeedHandler`). Its label and glyph name the ACT and therefore flip with state: «Прибрати з фіду» / `visibility_off` while included, «Додати у фід» / `visibility` while excluded — the state is carried by text, never by the key's tint (§1). It is **not** a body row: the control mutates this sheet's own aggregate, and component-canon §6b's *«a row control that mutates FlowOS state is the per-row button §6b forbids, and belongs on the dock»* admits no exception for a switch. Not `Danger` and not confirmed — the act is fully reversible by the same key, and a confirmation on a reversible toggle spends the weight §1 reserves for acts that are not. `SetIncludeInPublicFeed` has **no** aggregate guard, so law 4 gates nothing here; the key is nevertheless absent on a **Cancelled** slot, because the feed's own read (`GetPublishedForFeedByTenantIdsAsync`) requires `BookingOpen` and `Cancel` is terminal — a key whose effect can never be observed is the same lie as one the aggregate refuses. It IS offered on a **Draft**: a draft is a slot on its way to `BookingOpen`, so the toggle is a pre-setting, not a no-op. **It is also the one key here that does NOT raise `OnChanged`**: `FeedPage.SlotChanged` clears the selection, so raising it closes the sheet — correct for «Відкрити запис»/«Скасувати», where the slot's state has changed enough that the user is done with it, and wrong for a reversible toggle, which must leave the user in place to read the new label or flip it back. The «Заняття» row renders status and time, never feed inclusion, so nothing behind the sheet needs the refresh. Found by pressing the key on a live server, not by a test: no unit or component test hosts this sheet inside `FeedPage`, so every one of them passed while the sheet vanished on click. |
| `ClientDetail` | «Клієнти» | Редагувати/Зберегти · **Запросити як учня** · **Деактивувати** *(Danger)* | `Inactivate` throws on **Blocked**, no-ops on Inactive → the key shows only while **Active**; edit absent for an **erased** client. **Запросити як учня** (#2168): `InviteClientAsStudentHandler` throws on an **erased**, **Blocked**, or **already-linked** client → the key is absent in exactly those three cases, and present for an Active *or* Inactive client with no account. It is not destructive and takes no confirmation; it issues (or re-returns) a 14-day invitation link, shown in full and selectable — there is no email sender in the platform (#1967), so the practitioner sends it through a channel of their own. **The FlowPlate's quick actions (Написати · Записати ▸ · Оплата ▸, #6433) are not on this list because they are not dock keys — see "Body handoffs are not dock keys" below.** |
| `EnrollmentDetail` | «Навчання» | **Відкликати** *(Danger, Active only, #5245)* | `Enrollment.Withdraw(now)` refuses anything but **Active** (`enrollment.not_active`) → the key is absent for a **Completed** or **Withdrawn** (terminal) enrollment, matching the family's "ask the domain, do not invent the key" law; while a withdraw is in flight the key's own label switches to "…" and disables rather than a page-level busy overlay |
| `MembershipDetail` | «Абонементи» | Редагувати · **Призупинити** *(Danger)* | membership status |
| `OrderDetail` | «Замовлення» | **Скасувати** *(Danger)* | `Order.Cancel` **refuses a Pending order** — the row offered it anyway until #2520 |
| `WaitlistDetail` | «Черга» | Покинути чергу | queue position |
| `PractitionerDetail` | «Discover» / «Викладачі» | Стежити / Не стежити · (studio viewer) **status-gated collaboration key(s), see below** · (teacher viewer) **Зробити учнем** / Учень (#4953) | follow edge; **Зробити учнем** is offered only when the viewer's active facet is Teacher (`ActiveFacetState`, never "holds the role somewhere") and the row is not the viewer's own — `TeacherStudentEdge.Open()` refuses `teacher == student` (EDGE-001), so self is excluded from the key rather than left to reach the refusal; `GetStudentsForTeacherHandler` is the idempotency read behind the disabled «Учень» state. **The studio viewer's key is gated on `CollaborationStatus`, per law 4, #6420** (verified against `StudioCollaboration`'s own guards, not invented): no standing → **Запросити** (`InviteAsync`; `InviteCollaborationHandler` refuses only a LIVE standing, `practitioner.collaboration_already_exists`) · `Invited` **and the studio is the invite's own initiator** → **Відкликати** (`Withdraw`, refuses anything but `Invited` — `studio_collaboration.not_invited` — and refuses a non-initiator caller — `studio_collaboration.not_the_initiator`, DEC-129); when the practitioner is the initiator (a find-space request, #4785) the row keeps the disabled standing label instead — accepting/declining a request stays exclusive to «Запити»/`CollaborationRequestDetail` (DEC-129) · `Active` → **Призупинити** (`Pause`, refuses anything but `Active` — `studio_collaboration.not_active`; either party may pause, no initiator check) + **Завершити** *(Danger, confirmed, reason code — `End`, refuses a terminal status — `studio_collaboration.already_terminal`; either party may end)* · `Paused` **and the studio is the one who paused it** → **Відновити** (`Resume`, refuses anything but `Paused` — `studio_collaboration.not_paused` — and refuses a caller who did not pause it — `studio_collaboration.not_the_pausing_party`, DEC-129 point 3) + **Завершити**; when the practitioner paused it, only Завершити shows · `Declined`/`Withdrawn`/`Ended` → **Запросити знову** (same `InviteAsync` — `InviteCollaborationHandler.IsLive` explicitly excludes these three, so a fresh invite is accepted, not a duplicate). **Відкликати**/**Відновити**'s extra gate (initiator/pauser) requires `InitiatedBy`/`PausedBy` threaded onto the row projection alongside `CollaborationStatus` — without it a key could be offered that the aggregate refuses, the exact #2520 shape this law exists to prevent. |
| `StudentDetail` | «Учні» (`NewStudentsId`) | Привітати (primary, absent once greeted) · **Прибрати** *(Danger, #4953)* | `TeacherStudentEdge.Sever()` carries no refusal guard once the edge exists (and it always does — the row is loaded from a real edge), so **Прибрати** is offered in **both** greet states, unlike Привітати; never shares a glyph with the keys beside it (own icon, per law 3) |
| `CreditDetail` | «Оплати» (credit rows, #4904) | *(none — read-only)* | `SettleRefundCommand` only fires on a `Payment` already `RefundOwed`, not on an arbitrary over-settled `Order` — no refund key is offered until a command that applies to the `Order` exists (see `CreditDetail` spec → *Open*) |
| `SessionInterestDetail` | «Інтерес» (practitioner's incoming-signal cell, `Side="Practitioner"`) · «Інтерес» (student's own-signal cell, `Side="Student"`, #6235) | practitioner: **Підтвердити** (primary) · **Відхилити** *(Danger, confirmed)* — student: **Відкликати** (primary) | Every transition (`Acknowledge`/`Decline`/`Withdraw`) is legal only from `Open` — `SessionInterestRequest.EnsureOpen()` refuses otherwise (`relationships.interest_request_not_open`), so a resolved row offers no acting key on either side. Actor gating is the handlers' floor, not the sheet's: a wrong-party caller gets `relationships.interest_request_not_found`, the same code a missing request returns (non-disclosure by design) — see [`SessionInterestDetail` spec](../SessionInterestDetail/spec.md) |

## Body content parity — SlotDetail vs EventDetail (#5233)

`SlotDetail` and `EventDetail` render the **same underlying class** through two different lenses —
a host managing it from «Заняття» versus a student looking at it from the feed/calendar — and #5233
found they had drifted past the point the lens difference justifies: `SlotDetail`'s body carried only
status, day/date, time and capacity, while `EventDetail` already showed the same class's cover photo
(falling back to the hall's), teacher, hall, and price. A host looking at their own class saw less
about it than a student looking at the booking page for it. That is a content gap, not a canon
violation — the two sheets legitimately differ in dock keys, guards and entry point (`EventDetail`
opens from a booking/feed row for a student; `SlotDetail` opens from the admin «Заняття» row, including
a **Draft** slot no student-facing surface shows at all) — so the fix is **content alignment, not a
merge**. §6b's "one detail per feed-item kind" is about the *kind*, not about identical bodies;
`PaymentDetail` and `DebtDetail` show different amounts of the same underlying order for the same
reason.

**Correction to #5233's own triage:** its header comment (and `SlotDetail.razor`'s own #2532 comment)
claims `GetEventDetailQuery` "cannot even resolve a Draft slot". Verified live (2026-09-06, this task):
false as the code stands today — a Draft slot renders fully on `/me/event/{id}`, and neither
`GetEventDetailHandler` nor `IScheduleSlotRepository.FindAsync`'s own EF query filters by status
anywhere. The real reason `SlotDetail` needs its own query is narrower and still holds: `EventDetail`'s
data comes through `EventDetailClient`, which composes CRM/Payments/Booking/Practitioner for booking
state, trial eligibility and payment status — none of which a read-only admin content view needs, and
none of which belong in a query this surface would have to construct fake inputs for.

**What `SlotDetail` now also renders**, sourced from `GetSlotHostDetailQuery` (Scheduling-owned,
tenant-scoped like `GetSlotForEditQuery`, no status filter):

- **Hero photo band**, same `CoverImageUrl ?? HallPhotoUrl` fallback as `EventDetail` (#3304) — a class
  with no cover of its own shows the room it happens in; the empty-state tile is the last resort.
- **Teacher** — the assigned `StudioInstructor.DisplayName`, when an instructor is assigned.
- **Hall** — the assigned `Hall.Name`, when a hall is assigned.
- **Price** — `PriceKopecks`: no row when null, «Безкоштовно» at 0, `PublicPriceDisplay.Format()`
  otherwise (e.g. «250 ₴») — same formatter `EventDetail`'s price row uses (#5803), because this is
  the same class's price a visitor sees on the public card and booking page. **Not** `Money.ToDisplay()`.

**Discipline is deliberately NOT added as a row.** #5233's own triage suggested it belongs on this
list, reasoning from the DTO fields `EventDetail` happens to carry — but `EventDetail` itself never
renders `Discipline` anywhere in its markup; the field exists there only to drive trial-eligibility
logic, invisibly to the viewer. There is nothing to align *to*, so adding a discipline row to
`SlotDetail` would not be parity, it would be inventing a new element neither sheet shows today. If a
discipline row is ever wanted, that is a fresh design decision for both sheets, not a borrow.

All four fields resolve within the Scheduling module alone — `Hall` and `StudioInstructor` are both
Scheduling-owned entities, so no cross-module composition (of the kind `EventDetailClient` needs for
CRM/Payments/Booking) is required here.

## Create-form members (#2964)

Four surfaces are **create forms**, not item-open details: no existing item to render, so the sheet **is** the form. Three open from a feed cell's `AssistRow` "+" (§6b — *a nested menu uses the same `FlowMasterDetail`*); the fourth, `EnrolSheet` (#5245), has no cell-level "+" of its own and opens **only** as a body handoff from `ClientDetail`. They all still obey the law above: they render in the detail pane (never a nested `.pay-*`/bespoke sheet), and the create action lives on the dock, never an inline `.pay-sheet-acts` row.

| sheet | opens from | dock keys (beyond «Закрити») | notes |
|---|---|---|---|
| `RecordPaymentSheet` | «Записати платіж» (Payments cell «+», always) · «Оплата» (`ClientDetail`'s `FlowPlate`, client pre-filled and locked) | **Записати** (`check`, `Primary`) — disabled until **client** + amount + method chosen | **#4797** — client is now a required, resolved identity, never a free-typed name: opened from the Payments cell it is a required `FlowClientPicker` search over the tenant's CRM clients; opened from `ClientDetail`'s «Оплата» action it is that client, shown read-only (no picker — the entry point already answered "who"). desc/amount `FlowLineField`s + a method radiogroup fill the rest of the body (#2941 controls); records offline against the selected/preset client's real CRM client id (`PaymentClientId.ForCrmClient`, #4638/#3638) — never the recording host's own actor id, which is what a free-typed name silently allowed before |
| `SendNotificationSheet` | «Надіслати» (Notifications cell «+») | **Надіслати** (`check`, `Primary`) — disabled until channel/template/recipient valid | `FlowSelect` channel+template, `FlowClientPicker` recipient, optional correlation `FlowLineField` |
| `JoinWaitlistSheet` | «Записати в чергу» (Waitlist cell «+») | **Записати** (`check`, `Primary`) — disabled until client + slot chosen | `FlowClientPicker` + `FlowSlotPicker` |
| `EnrolSheet` | «На навчання» (`ClientDetail`'s `FlowPlate` only — no generic trigger) | **Записати** (`check`, `Primary`) — disabled until a **Published** path is chosen | **#5245** — the stricter of the family's two client-identity precedents: unlike `RecordPaymentSheet`, this sheet has no dual mode at all, because "who" only ever answers from an already-open client card (the DoD's own "не пікер" bar for the client, matching #4797/#4805). The client renders **locked**, never a `FlowClientPicker`. The one real choice left is **which** curriculum — an option-list radiogroup over the tenant's `Published` learning paths (`ILearningPathClient.GetTenantPathsAsync`, `LearningPathStatus.Published`), the same option-row shape `RecordPaymentSheet`'s method picker uses. Calls `IEnrollmentClient.EnrolAsync`; a localized `enrollment.already_enrolled` refusal (the same client tapped twice, or already holds an open enrollment from another tab) renders under the body, same slot every sibling's error uses |

Before #2964 these three shared a page-local `.pay-*` bespoke chrome (own scrim + rounded card + grip + inline acts row) — the exact stacking-context / parallel-implementation the family law forbids; #2941 had already migrated their *controls* to forms canon, and #2964 finished the job by moving the *chrome* into the family.

## Body handoffs are not dock keys (#4805)

`ClientDetail` (via `CrmClientDetail`'s `FlowPlate`) carries its quick actions in the **body**, not the dock — since #6433 grouped by intent: «Написати» (message) · «Записати» ▸ «Заняття» (create booking) / «Навчання» (enrol into a curriculum, #5245) · «Оплата» ▸ «Внести» (record payment) / «Абонемент» (open membership) / **«Чек»** (online checkout for this client, only with a Connected online rail — #6433). A group discloses its sub-row inline in the body, never as a sheet (component-canon §6b); arrangement and gates: [`CrmClientDetail/spec.md`](../CrmClientDetail/spec.md) → *FlowPlate grouped by intent*. Law 2 in [`component-canon.md`](../../component-canon.md) §6b ("actions live on the dock, never as an inline button row") governs actions on **this sheet's own aggregate** — edit, invite, deactivate, all of which mutate `Client` directly. These five do not: each is a hand-off into a **different** aggregate's create/detail flow, using this client as its already-known subject. That distinction is why they may live in the body — not an exception to the law, a different case the law's wording didn't yet name.

Each quick action is wired only when the host supplies its handler (`HasDelegate`, #2067 — never a dead button):

- **«Чек»** (#6433) → navigates to `/admin/payments/checkout?clientId={ClientId}`, which renders the client **locked**, same bar as «Заняття». A navigation, not a sheet: the checkout is a create form with its own success state (the handoff link and the monobank QR, #6360), and the page already exists. «Назад» from it returns here before a checkout is generated and to the created payment afterwards (`pages/admin/payments/checkout/spec.md`).
- **«Внести»** (was «Оплата» until #6433) → `RecordPaymentSheet`, rendered in the feed's own detail pane, with `PresetClient` set to this client (read-only, no picker — #4797).
- **«Заняття»** (under «Записати» since #6433) → navigates to `/admin/bookings/new?clientId={ClientId}` (§6b's `?type=`/`?date=` preselect precedent, #3304), where the form renders the client **locked** (no picker) rather than merely preselected — the stricter of the two existing precedents, matching «Внести»'s own bar ("client pre-filled and not editable", #4805). This is a **navigation**, not a nested sheet: booking creation has no cell-level «+» trigger of its own today (unlike Payments), so it stays the standalone form rather than gaining a second, divergent implementation as a sheet.
- **«Написати»** → `SendNotificationSheet`, rendered in the feed's own detail pane, with `PresetClient` set to
  this client (read-only, no picker — same hand-off `RecordPaymentSheet` established for «Оплата», #4797).
  This closes #5239: `OnMessageClick` had been declared on `CrmClientDetail` since #1631 but never forwarded
  through `ClientDetail`, so the FlowPlate action and the Контакт section's Telegram row (#4789) rendered
  nothing for every client, connected or not — this line previously read "unchanged, existing wiring",
  which was the stale premise. Channel and template stay open on the form (Telegram is the default, not a
  lock): the FlowPlate action is a general "message this client" hand-off, not a Telegram-only one — only
  the Контакт section's own Telegram row is gated on `IsTelegramConnected`.
- **«Абонемент»** — unchanged, existing wiring.
- **«На навчання»** (#5245) → `EnrolSheet`, rendered in the feed's own detail pane, with `PresetClient`
  set to this client (read-only, no picker — same hand-off `RecordPaymentSheet` established for «Оплата»,
  #4797). Unlike every action above it, this one has **no other entry point at all** — `EnrolSheet` is not
  reachable from any cell's own «+» (there is no «Навчання» create trigger; the cell is read-only from the
  studio side, `AllowsCreate: false` in `FeedGroupPolicy`), so the client is **always** locked here, never
  optionally so.

Gating for all five is inherited, not re-checked: the «Клієнти» cell that is this sheet's only entry point is itself a host-facet surface (`AppFacet.Host` + `FlowOSRoles.Host`), and «Записати»'s target route carries its own existing `AdminDisciplineGateLayout` gate unchanged. Neither action introduces a new permission check.

## Discrepancies

- **Three sheets still wore the dismissal's glyph on a destructive key** — `BookingDetail`, `SlotDetail`, `MembershipDetail` all used `"close"` for a `Danger` action, the exact defect #2491 fixed in `EventDetail`. **Fixed in #2621** (they now carry `cancel`), and the law is written here so the next sheet inherits it instead of rediscovering it. The reason it recurred is the reason this spec exists: **a law that lives in one PR's prose is not a law, it is a memory.**
- **The icon set has no distinct *suspend* / *archive* glyph.** `MembershipDetail`'s «Призупинити» and `ClientDetail`'s «Деактивувати» both fall back to `cancel`, which reads as *void/undo* rather than *pause*. `ClientDetail` shipped with `"archive"` (#2613) — a name FlowIcon does **not** know, so it rendered **nothing at all**. That is now a failing test rather than an invisible key, but the underlying gap is real: **the vocabulary is missing a glyph, and two different acts are sharing one.** A canon decision (draw it), not a component bug.
- **`SlotDetail` shipped with the same class-name prefix as `SpaceDetail` — "spd" for both Slot-Detail
  and Space-Detail — and every one of its rules therefore rendered as raw browser defaults from the
  start** (found in #5233, while adding this task's own content). `SpaceDetail.razor.css` legitimately
  owns `.spd-shell`/`.spd-hero`/`.spd-row*`; `SlotDetail.razor`'s markup used the identical names but
  its OWN `.razor.css` defined none of them, so Blazor's per-component CSS scoping matched nothing —
  the exact #5176 shape (a build that stays clean, and a grep for the class that finds it, in the wrong
  component's file). Renamed to `.sld-` and given its own copy of the shell/hero/row rules.
- **`WaitlistDetail`'s «Покинути чергу» is `Primary`, not `Danger`.** Leaving a queue forfeits a position that a cancellation may never offer again (#2602). Whether that is destructive enough for a Danger key is a product judgement, recorded rather than decided here.
