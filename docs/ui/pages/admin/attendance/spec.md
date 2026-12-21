# Attendance (`/admin/attendance`) — page spec

Board: `canvas/Attend.html`, `canvas/AttendDark.html` — via `docs/ui/redesign/board-index.md`; the old `mockup.html` was removed (#8174).

> **D14 (DEC-211, owner 2026-10-12):** the mark flow is the sheet **«Хто прийшов»** (opened from «0 / N відмітити →» in the slot sheet and from the «Відмітити» action): rows with the «присутня» switch, the alert «250 ₴ не оплачено» + «Прийняти», «+ Прийшла без запису», dock «Назад · Усі прийшли · Готово». A walk-in creates a confirmed booking, the mark and, when needed, the on-the-spot payment in one action. **In code (#7351) behind `Release.Attendance.WhoCameSheet`:** `WhoCameList` inside the class roster of `EventDetail` — a switch per student, the counter «N з M», the payment mark and, under a present student whose order still owes, «250 ₴ не оплачено» + «Прийняти» (cash on the booking); the dock is «Назад · Усі прийшли · Готово» (once no student waits for an answer the middle key is the class's own «Завершити», so the roster can still be closed). «вперше» is not drawn: no read says it yet. A student already ruled «не з'явився» has a disabled switch — the aggregate does not re-mark an absence. **A sealed class (#9161, DEC-390, `Release.Attendance.SealedRosterCorrection`):** inside 48 hours of its end the list is corrected on boards `AttendSealed` / `DeskAttendSealed` — see the EventDetail spec; the same sheet, the rows the record allows are editable, the others say why they are not.

| field | value |
|---|---|
| **Route** | `/admin/attendance` — **a redirect, not a screen** |
| **Page file** | `src/Web/FlowOS.Web.UI/Components/Pages/Admin/Attendance/AttendancePage.razor` (a redirect: `OnInitialized` → `/calendar`) |
| **Layout** | — (nothing renders; the redirect fires on init) |
| **Auth** | auth (gate) |
| **Archetype** | none — **and deliberately not a feed cell** (see below) |
| **Canon** | `components/EventDetail/spec.md` → the class roster · ADR-0012 · page-canon §6 |
| **Status** | **retired (#2527, epic #2473)** — the one surface in the epic that is **not** folded into a cell, on purpose. |

## Why this one is not a feed cell

**The reason is not the UI.** This page wrote the **superseded** attendance model. There are two:

- **`AttendanceRecord`** — one record per booking, `Pending` / `Present` / `NoShow`. This page's model.
- **`ActOccurrence` + parts** — the **roster**, opened *on the class* and marked per person (#2276/#2278).

**ADR-0012 is explicit:** the `ActOccurrence` aggregate and the `IPresenceProof` port are *"the constitutional successor of `AttendanceRecord`"*.

So folding this list into a cell would have **preserved a superseded write path inside the new IA** — dressing the old model in new clothes and making it **harder** to remove later, not easier. That is the opposite of what this epic exists for. page-canon §6 provides for exactly this judgement (*"anything a feed would misrepresent stays as it is, with the reason stated"*); here the honest reading is stronger still — **the surface is redundant**, not merely ill-suited.

## Its job already has a home

Attendance is marked **where it happens**: on the class, from its roster — `EventDetail` → **«Провести заняття»**. You open the class and conduct it. You do not go hunting for a client, and then for one of that client's bookings, in order to say that someone showed up.

That is why the route redirects to the **calendar**: it is where you find the class whose attendance you are marking.

## Where each capability went

| The retired screen could… | …and now |
|---|---|
| pick a client, then pick one of their bookings | gone. The class is the subject, not the client — you conduct a class, you do not audit a person. |
| **Mark Present** | the class roster's per-person **«Присутній»** (the successor model). |
| **Mark NoShow** | the roster's *not-fulfilled* record. |

## Explicitly NOT done here

- **`AttendanceRecord` itself is untouched** — the aggregate, its repository, its endpoints and its data all remain. ADR-0012 lists **"`AttendanceRecord` disposition"** as an **open question**, and a fold PR is not where that gets decided. Only the **UI path** goes.
- **No «Відвідування» cell.** If a studio-wide *"who is still unmarked"* lens is wanted, it is a **new cell over the successor model** (`ActOccurrence` parts) — **not** a projection of the old one — and it needs its own issue.

## Discrepancies / backlog

- The two models coexist until ADR-0012's open question is closed. This change removes the *UI* that kept the old one reachable, which is a precondition for closing it, not a substitute.
