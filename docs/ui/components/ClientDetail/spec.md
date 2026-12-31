# ClientDetail — spec

| field | value |
|---|---|
| **Type** | `ClientDetail` |
| **Source** | `src/Web/FlowOS.Web/Components/Shared/ClientDetail.razor` |
| **Canon** | **[The detail-sheet family](../DetailSheet/spec.md)** — the law it obeys, and the table naming its dock keys and the aggregate guards behind them · component-canon §6b |
| **Status** | spec-done (#2621) |

## What it is

A member of the **detail-sheet family**: the drill-in of one feed-item kind (§6b — one detail per kind). It renders in `FlowMasterDetail`'s detail pane, carries its actions on the **dock**, and **never opens a sheet of its own** — with one exception drawn on an approved board: «Відвідування ›» raises the list of the person's classes over the card (`StudentCardVisits`, #13873); it is read only and carries no keys.

**Its behaviour is specified by the family, not restated here.** See [the family spec](../DetailSheet/spec.md) for the law (no nested sheets · actions on the dock · a destructive key is Danger, confirmed, and does not wear the dismissal's glyph · the keys are the aggregate's rules, not the retired screen's habits) and for this sheet's own row in the members table — what it opens from, which dock keys it shows, and which domain guard each key respects.

Restating it here is exactly what this spec refuses to do: eleven copies of one law drift apart at the first change to it.

## Change log (pointer only — the content lives in the family spec)

- **#9483** — the card's keys are the foot (D52-K1): «Написати | Запросити · Подзвонити · Ще · Записати», «Записати» the main one. «Ще» (owner, 04.11) lists the rest — Оплата, Абонемент, Навчання, Чек; it never opens a sheet of its own. Its final form (a popover over the key, each row a step inside this detail) waits for boards `StudentCardMore` / `DeskStudentCardMore`.
- **#7486 layer 9** (D52-X15, ratified by the owner 11.12; boards `StudentCardMore`, `StudentMergePick`, `StudentMergeConfirm` and their `Desk*` twins) — «Обʼєднати картки» is the last row of «Ще», drawn for the owner and the administrators (the note's authority, DEC-271) and never on a merged or erased card. The host (`FeedPage`) opens `ClientMergeSheet` in place of the card: «З ким обʼєднати?» — a search by name, phone or email, «Схожі» (the same phone, email or name), «Усі учні», and under them «Учня з іншим обліковим записом обʼєднати не можна — його немає в списку.»; a card the merge would refuse is in neither list (`GetMergeCandidatesQuery` reads `Client.MergeRefusal`). A tap opens the confirmation: «Залишиться» / «Приєднається» (the card with an account always stays, else the one the host started from — `Client.MergeRoles`), what moves, «Скасувати обʼєднання не можна.», and one key «Обʼєднати» in the middle of the dock (D52-K20). No «Назад» (D52-E2): the scrim and Esc lead back to the card. After the merge the survivor's card opens; a refusal says «Не вдалося обʼєднати картки. Нічого не змінилося.» and the authority is asked again at the moment of the write.

- **#6621** — «Активувати»: an Inactive client can be reactivated from the dock (the mirror of «Деактивувати», same slot, no confirmation). See the family spec's `ClientDetail` row.

- **#5245** — a fifth body quick action, «На навчання» (`OnEnrolClick` → `EnrolSheet`), joins the four #4797/#4805 established. See [the family spec](../DetailSheet/spec.md) → *Body handoffs are not dock keys* and → *Create-form members* for what it does and why it may live in the body.

## Sheet grammar (#6726)

Follows [The sheet grammar](../DetailSheet/spec.md#the-sheet-grammar--labelled-facts-one-amount-line-one-badge-row-6721) **through the component it hosts, and not in its own markup — decided, not omitted.** `ClientDetail` is a wrapper: the record the operator reads is [`CrmClientDetail`](../CrmClientDetail/spec.md), which follows the grammar for its head (the status badge); what `ClientDetail` itself adds is the invite link, the inactivation confirm and — in edit mode — an **edit form** (§4a: flat line-fields, actions on the dock). A form's rows are inputs, so there is no read-only fact to caption and no state to badge; applying the grammar to them would turn inputs into labels.
