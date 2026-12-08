# Demand nearby (`/practitioner/demand`) — page spec

| field | value |
|---|---|
| **Route** | `/practitioner/demand` |
| **Page file** | `src/Web/FlowOS.Web/Components/Pages/Practitioner/TeacherDemandPage.razor` |
| **Layout** | MainLayout |
| **Auth** | `AuthorizationPolicies.Practitioner` |
| **Flag** | `Release.Relationships.Seek` — off: the address goes to `/me/feed` and the menu has no row |
| **Board** | `canvas/TeachDemandNearby.html` and its states `…All`, `…Empty`, `…AllEmpty`, `…NoProfile`, `…Qr`, with their `Desk*` copies — via [`board-index.md`](../../../redesign/board-index.md) |

## Purpose

The teacher sees which groups students are looking for near them and shares their own «Шукаю» form (D52-X63e, #12375). Entered from «Усе про викладання» → «Попит поруч», a row and never a tile.

## Behaviour

- **Form row**: the public address of `/p/{slug}/шукаю`, «Поділитися», «QR». Drawn only while that address answers (an unpublished profile has no row).
- **Groups**: those of the public «Попит» (three people and more, no names, nobody near already holding such a class), in the profile's city or online, the largest first. «Мої напрями» keeps the profile's disciplines; `?all=true` («Усі напрями») shows every discipline of the same places. «Створити» opens the class wizard with the group's discipline, days, hour and format.
- **QR** (`?qr=true`): a sheet on a phone with «Поділитися · Копіювати · Готово»; from 768 px a panel beside the list with «Поділитися», «Копіювати» and ✕.

## States

| State | Handling |
|---|---|
| loading | skeleton |
| error | `FlowErrorState` with retry |
| no city or no disciplines in the profile | «Вкажіть місто й напрями…», «Заповнити профіль ›»; no chips |
| nothing of my disciplines | «Поки поруч не шукають ваших напрямів.», «Увесь попит ›» |
| nothing in the city and online | «У <місті> поки немає групи від 3 людей.» |

## Difference from the board

The board's example row «індивідуальне · онлайн» does not exist in the data: online is a format of its own, so an online group reads «онлайн».
