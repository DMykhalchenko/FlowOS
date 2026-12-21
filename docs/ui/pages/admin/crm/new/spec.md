# «Додати учня» (`/admin/crm/new`) — redirect to the sheet

| field | value |
|---|---|
| **Route** | `/admin/crm/new` — a redirect, not a screen (#9445, owner 03.11) |
| **Page file** | `src/Web/FlowOS.Web.UI/Components/Pages/Admin/Crm/CreateClientPage.razor` (redirect only) |
| **Sheet** | `src/Web/FlowOS.Web/Components/Shared/AddStudentSheet.razor` |
| **Board** | `canvas/StudentAdd.html`, `canvas/StudentAddInvite.html`, `canvas/DeskStudentAdd.html`; after: `canvas/FeedClientsCreated.html`, `canvas/InviteStudentCreated.html` — via [`board-index.md`](../../../../redesign/board-index.md) |
| **Эталон** | D52-K1 (label-less circle key), D52-C8 (the created row is lit, one toast) |

## Behaviour

- The page is gone. `/admin/crm/new` replaces itself with `/me/feed?group=clients&add=true`: «Учні» with the sheet open. «Додати учня» on the cell opens the same sheet in place (a sheet on the phone, the right panel from 1024 px — `FlowMasterDetail`); closing it drops `?add`.
- One sheet for a space and a teacher: **Імʼя**, **Прізвище · необовʼязково**, **Телефон або email** (a phone OR an e-mail is enough, #6123 — a value with `@` is the e-mail, anything else the phone), the switch **«Запросити в FlowOS»** and the consent line.
  - **Space, switch off (default):** the record only (`AddStudentAsync`, surname optional); the person lands on «Учні» (all of it open) with the new row lit and the toast «Створено · Відкрити» (`FeedClientsCreated`).
  - **Space, switch on:** the record, then `InviteClientAsStudentAsync`; the sheet becomes «Запрошення створено» — the link and its QR (`InviteStudentCreated`); the key «Готово» returns to «Учні» with the new row lit.
  - **Teacher:** no switch. A teacher owns no client records (clients belong to a space, DEC-097), so the sheet always invites (`ITeacherStudentInvitationClient.InviteAsync`, name = first + last); «Очікують відповіді» lists the pending invitations. It opens over «Мої учні» (`/practitioner/students?add=true`).
- The primary key is a label-less circle on the dock (D52-K1); its `aria-label` is «Додати» (switch off) or «Додати й запросити» (on), «Готово» after an invitation.
- Not built: the row «Імпорт зі списку (CSV)» that the boards draw — there is no CSV import screen or handler in the code yet (`ImportClients` is a board only), so the sheet omits the row rather than link to a route that does not exist.
