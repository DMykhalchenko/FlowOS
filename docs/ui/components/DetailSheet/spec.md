# The detail-sheet family — spec

| field | value |
|---|---|
| **Members** | *Item-open:* `EventDetail` · `BookingDetail` · `ClientDetail` · `SlotDetail` · `WaitlistDetail` · `OrderDetail` · `MembershipDetail` · `PractitionerDetail` · `PaymentDetail` · `SpaceDetail` · `StudentDetail` · `CreditDetail`. *Create-form (§6b nested menu):* `RecordPaymentSheet` · `SendNotificationSheet` · `JoinWaitlistSheet` |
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
| `BookingDetail` | «Бронювання» | **Скасувати** *(Danger)* → asks the **reason only** | `Booking.Cancel` computes the deadline itself; the retired form made the operator type both sides of the check (#2536). That the AGGREGATE owns the deadline is why the operator no longer types it — it was never a licence for the SHEET to offer the key regardless: the same window gate as `EventDetail` applies here (#4344), using the `ClassStartUtc` this sheet already renders. When that value is **unknown** (null) the key stays — an unknown is not a closed window, and the domain still refuses and reports legibly — which is the one place these two sheets deliberately differ |
| `SlotDetail` | «Заняття» | Відкрити запис · **Скасувати** *(Danger)* | slot status; **Скасувати** is offered only **before the class begins** — `ScheduleSlot.Cancel` refuses a started/past class (`schedule.slot_already_started`, #3230), the same freeze `UpdateTimeRange` and `EventDetail`'s Перенести respect. The edit form's «Скасувати подію» (`CreateSlotPage`) obeys the same guard. **#4471 (Feature #4401)** — an outlined, `--ouchre-ink` «Викладач недоступний» badge (`.spd-badge--unavailable`, same outlined-record-state family as `EventDetail`'s roster badges) renders when the assigned instructor has a conflicting personal-calendar busy block over this session (`IScheduleAdminClient.HasPractitionerUnavailableConflictAsync`, composing `GetPractitionerCalendarConflictsHandler.HandleForStudioAsync` tenant-scoped). Not a dock key — a read-only status, so it carries no guard beyond its own presence, and the render path never sees more than `StudioCalendarConflictDto`'s bare `Unavailable` flag (no Title, no reason, no personal-event content) |
| `ClientDetail` | «Клієнти» | Редагувати/Зберегти · **Запросити як учня** · **Деактивувати** *(Danger)* | `Inactivate` throws on **Blocked**, no-ops on Inactive → the key shows only while **Active**; edit absent for an **erased** client. **Запросити як учня** (#2168): `InviteClientAsStudentHandler` throws on an **erased**, **Blocked**, or **already-linked** client → the key is absent in exactly those three cases, and present for an Active *or* Inactive client with no account. It is not destructive and takes no confirmation; it issues (or re-returns) a 14-day invitation link, shown in full and selectable — there is no email sender in the platform (#1967), so the practitioner sends it through a channel of their own. **The FlowPlate's «Написати»/«Абонемент»/«Записати»/«Оплата» quick actions are not on this list because they are not dock keys — see "Body handoffs are not dock keys" below.** |
| `MembershipDetail` | «Абонементи» | Редагувати · **Призупинити** *(Danger)* | membership status |
| `OrderDetail` | «Замовлення» | **Скасувати** *(Danger)* | `Order.Cancel` **refuses a Pending order** — the row offered it anyway until #2520 |
| `WaitlistDetail` | «Черга» | Покинути чергу | queue position |
| `PractitionerDetail` | «Discover» / «Викладачі» | Стежити / Не стежити | follow edge |
| `CreditDetail` | «Оплати» (credit rows, #4904) | *(none — read-only)* | `SettleRefundCommand` only fires on a `Payment` already `RefundOwed`, not on an arbitrary over-settled `Order` — no refund key is offered until a command that applies to the `Order` exists (see `CreditDetail` spec → *Open*) |

## Create-form members (#2964)

Three surfaces are **create forms**, not item-open details: a feed cell's `AssistRow` "+" opens them (§6b — *a nested menu uses the same `FlowMasterDetail`*), and there is no existing item to render — the sheet **is** the form. They still obey the law above: they render in the detail pane (never a nested `.pay-*`/bespoke sheet), and the create action lives on the dock, never an inline `.pay-sheet-acts` row.

| sheet | opens from | dock keys (beyond «Закрити») | notes |
|---|---|---|---|
| `RecordPaymentSheet` | «Записати платіж» (Payments cell «+», always) · «Оплата» (`ClientDetail`'s `FlowPlate`, client pre-filled and locked) | **Записати** (`check`, `Primary`) — disabled until **client** + amount + method chosen | **#4797** — client is now a required, resolved identity, never a free-typed name: opened from the Payments cell it is a required `FlowClientPicker` search over the tenant's CRM clients; opened from `ClientDetail`'s «Оплата» action it is that client, shown read-only (no picker — the entry point already answered "who"). desc/amount `FlowLineField`s + a method radiogroup fill the rest of the body (#2941 controls); records offline against the selected/preset client's real CRM client id (`PaymentClientId.ForCrmClient`, #4638/#3638) — never the recording host's own actor id, which is what a free-typed name silently allowed before |
| `SendNotificationSheet` | «Надіслати» (Notifications cell «+») | **Надіслати** (`check`, `Primary`) — disabled until channel/template/recipient valid | `FlowSelect` channel+template, `FlowClientPicker` recipient, optional correlation `FlowLineField` |
| `JoinWaitlistSheet` | «Записати в чергу» (Waitlist cell «+») | **Записати** (`check`, `Primary`) — disabled until client + slot chosen | `FlowClientPicker` + `FlowSlotPicker` |

Before #2964 these three shared a page-local `.pay-*` bespoke chrome (own scrim + rounded card + grip + inline acts row) — the exact stacking-context / parallel-implementation the family law forbids; #2941 had already migrated their *controls* to forms canon, and #2964 finished the job by moving the *chrome* into the family.

## Body handoffs are not dock keys (#4805)

`ClientDetail` (via `CrmClientDetail`'s `FlowPlate`) carries four quick actions in the **body**, not the dock: «Написати» (message), «Абонемент» (open membership), «Записати» (create booking), «Оплата» (record payment). Law 2 in [`component-canon.md`](../../component-canon.md) §6b ("actions live on the dock, never as an inline button row") governs actions on **this sheet's own aggregate** — edit, invite, deactivate, all of which mutate `Client` directly. These four do not: each is a hand-off into a **different** aggregate's create/detail flow, using this client as its already-known subject. That distinction is why they may live in the body — not an exception to the law, a different case the law's wording didn't yet name.

Each quick action is wired only when the host supplies its handler (`HasDelegate`, #2067 — never a dead button):

- **«Оплата»** → `RecordPaymentSheet`, rendered in the feed's own detail pane, with `PresetClient` set to this client (read-only, no picker — #4797).
- **«Записати»** → navigates to `/admin/bookings/new?clientId={ClientId}` (§6b's `?type=`/`?date=` preselect precedent, #3304), where the form renders the client **locked** (no picker) rather than merely preselected — the stricter of the two existing precedents, matching «Оплата»'s own bar ("client pre-filled and not editable", #4805). This is a **navigation**, not a nested sheet: booking creation has no cell-level «+» trigger of its own today (unlike Payments), so it stays the standalone form rather than gaining a second, divergent implementation as a sheet.
- **«Написати»** / **«Абонемент»** — unchanged, existing wiring.

Gating for all four is inherited, not re-checked: the «Клієнти» cell that is this sheet's only entry point is itself a host-facet surface (`AppFacet.Host` + `FlowOSRoles.Host`), and «Записати»'s target route carries its own existing `AdminDisciplineGateLayout` gate unchanged. Neither action introduces a new permission check.

## Discrepancies

- **Three sheets still wore the dismissal's glyph on a destructive key** — `BookingDetail`, `SlotDetail`, `MembershipDetail` all used `"close"` for a `Danger` action, the exact defect #2491 fixed in `EventDetail`. **Fixed in #2621** (they now carry `cancel`), and the law is written here so the next sheet inherits it instead of rediscovering it. The reason it recurred is the reason this spec exists: **a law that lives in one PR's prose is not a law, it is a memory.**
- **The icon set has no distinct *suspend* / *archive* glyph.** `MembershipDetail`'s «Призупинити» and `ClientDetail`'s «Деактивувати» both fall back to `cancel`, which reads as *void/undo* rather than *pause*. `ClientDetail` shipped with `"archive"` (#2613) — a name FlowIcon does **not** know, so it rendered **nothing at all**. That is now a failing test rather than an invisible key, but the underlying gap is real: **the vocabulary is missing a glyph, and two different acts are sharing one.** A canon decision (draw it), not a component bug.
- **`WaitlistDetail`'s «Покинути чергу» is `Primary`, not `Danger`.** Leaving a queue forfeits a position that a cancellation may never offer again (#2602). Whether that is destructive enough for a Danger key is a product judgement, recorded rather than decided here.
