# BecomeTeacherSheet — component spec

| field | value |
|---|---|
| **Component** | `src/Web/FlowOS.Web/Components/Shared/BecomeTeacherSheet.razor` |
| **Used by** | [`/activate`](../../pages/activate/spec.md) |
| **Boards** | `canvas/BecomeTeacher*.html` (phone), `canvas/DeskBecomeTeacher*.html` (1440) — via [`board-index.md`](../../redesign/board-index.md) |
| **Issue** | #8497 |

## What it is

The sheet a person fills before becoming a teacher. Three line rows (label 12 over value 16, hairline, 56 px) that **open in place, one at a time**:

| Row | Open state | Rule |
|---|---|---|
| Що викладаєте | the discipline picker (`DisciplineMultiSelect`, Cloud mode, at most `DisciplineSelectionLimit.Max`), «Готово» returns | same picker as the teacher's settings |
| Публічна сторінка | prefix «flowos.in.ua/p/» + a field; `Адреса вільна ✓` / `Ця адреса вже зайнята. Спробуйте <variant>` / `Лише латинські літери, цифри й дефіс, від 3 символів`; the line «Змінити її можна пізніше, але старі посилання перестануть працювати» | prefilled from the account's name; checked as the person types by `CheckTeacherSlugHandler` (advisory — `ActivateTeacherHandler` repeats the rule inside the write) |
| Де | «Місто», free text with up to three hints from a resource list | a city only; no directory, no place stored beyond the city |

## Confirm

On a phone the one key «✓ Стати викладачем» is the **dock's** (`ShellDockState.EnterOver`, enabled when disciplines, a free address and a city are set); from 1024 px it is a pill inside the panel (the viewport is asked through `flowosIsNarrow`). It submits the sheet's `<form method="post" action="/account/activate-teacher">` natively — the endpoint refreshes the auth cookie, which a circuit callback cannot — so the form carries no Blazor `@onsubmit` (Blazor would swallow the POST).

## Scope

A teacher is a platform actor: no `TenantId` anywhere in the sheet, the check or the command.
