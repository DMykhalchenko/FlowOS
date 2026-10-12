# Заготовка ТЗ · F-36 · F-26 · F-28 · F-06 · Шрифты D1: Cormorant Garamond + Golos Text (T1, сквозное)

Trace ID: N/A (исследовательский отчёт, не канон) · Снято: 2026-10-12 · Ветка `fix/bug-landing-html-ships-the-reconnect-ban-7236` @ `9076ad003`
Источник: `../registry/F-system-offroute.md` (§0, §4, §5), `../registry/E-staff-platform.md` (находка 4). Ссылки без префикса — от `src/Web/FlowOS.Web/`. Тир T1: P8 сквозной, меняет токены, `@font-face`, лицензии, письма, OG; не поверхность, а инфраструктурная.

## 1. Назначение
Перенос типографики по D1/R14: Cormorant Garamond — имена и названия сущностей в hero и заголовки шторок; Golos Text — весь остальной интерфейс, включая строки списков. Затрагивает все поверхности (P8:V в матрице), письма (F-26), OG-карточку (F-28), `FlowErrorState` (F-06), Platform (E-8…E-13).

## 2. Данные (что есть сегодня)
| Элемент | Значение | Файл:строка |
|---|---|---|
| Токены | `--sans: 'Zen Kaku Gothic New', system-ui, sans-serif`; `--serif: 'Zen Old Mincho', Georgia, serif`; `--num: 'Zen Kaku Gothic Antique', system-ui, sans-serif` | `wwwroot/css/radzen-theme.css:558-560` |
| `@font-face` | 41, пять семейств: Zen Kaku Gothic New, Zen Kaku Gothic Antique, Zen Old Mincho, Onest (кириллица `--sans`), Spectral (кириллица `--serif`) | `radzen-theme.css:24-155` |
| Серифом на кириллице | Spectral (не Zen Old Mincho) | `radzen-theme.css:9-14`, `wwwroot/fonts/README.md` |
| Файлы | 37 `.woff2`, лицензии OFL (Onest, Spectral, ZenKakuGothic, ZenOldMincho) | `wwwroot/fonts/`, `wwwroot/fonts/licenses/*.txt` |
| Cormorant / Golos | **нет** (ни `.woff2`, ни `@font-face`, ни лицензии) | поиск по `src`, `tests`: пусто |
| Использование `--serif` | 181 раз в `Components/**` и `wwwroot/css/**` (CI §5 №10: 141/83 — расхождение не разбирали) | рег. F §5 |
| Литералы мимо токенов | `'Zen Old Mincho'` в fallback `var(--serif, …)`, `'Zen Kaku Gothic New'` в `var(--sans, …)` (CI §5 №10: 43 файла) | `AssistRow.razor.css:69`, `PublicClassCard.razor.css:56`, `StudioSettingsBody.razor.css:373`, `SchedulePage.razor.css:13,75,84` |

## 3. Действия (что надо сделать — перечень, без решений)
Добавить семейства самохостом рядом со старыми; переключить токены; обновить письма; обновить эталон; E2E-базлайны; лицензии.

## 4. Состояния
Кириллица и веса Cormorant/Golos, tabular-nums у Golos, метрики строки (масштаб `FlowCard` зависит от `line-height`, CI §5 №10) — *не проверены*.

## 5. Адаптив
Не применимо.

## 6. Что меняет v3.1 (по решениям D12)
| Код | Было → станет | Решение |
|---|---|---|
| Токены | `--serif` Zen Old Mincho → второй токен `--display` (Cormorant Garamond); `--serif` выводится из обращения; `--sans` → Golos Text | D12-H1 (DEC-194, DEC-199) |
| Где `--display` | имена и названия сущностей в hero, заголовки шторок **и заголовки страниц** («Розклад», «Нове заняття», 404); day-divider и строки — Golos | D12-H2 ⚑ |
| Письма | стек меняется без подгрузки (Georgia); Staff/Platform — только токены | D12-H3 |
| OG | `og-default.png` перерисовывается отдельной задачей | D12-E4 |

## 7. Конфликты и зависимости
Guard: `tests/Architecture/FlowOS.Tests.Architecture/FontAttributionGuardTests.cs:27-34` — массив `Bundled` по префиксам (zen-kaku-gothic-new-, zen-kaku-gothic-antique-, zen-old-mincho-, onest-, spectral-); новое семейство вносить сюда, в `NOTICE`, в `licenses/` (assert'ы FONT-000…004). `ExternalCssImportGuardTests` (запрет внешнего `@import` Google Fonts), `DesignTokenDocFidelityGuardTests` (`docs/ui/design-tokens.md:135-137`), `ThemeSingleCarrierGuardTests`. CSP `font-src 'self'` (`Middleware/SecurityHeadersMiddleware.cs:106,122,156`, по CI §2.9). Эталоны под правку: `docs/product/design-concept.md:149-158,283` (Cormorant в «rejects»), `docs/ui/design-tokens.md:135-137`, `.claude/skills/frontend-ux/references/washi-tokens.md`, `docs/ui/components/EmailLetter/spec.md:65,365,406-413,467`. Вордмарк — геометрия, не шрифт (`Components/Brand`, `FlowWordmark`). Telegram Mini App — `system-ui`, токенов нет (`wwwroot/telegram-miniapp/app.css:29`). Зависит от HO шага 3c.

## 8. Новые строки локализации
Нет.

## 9. Открытые вопросы (после D12)
- Кириллица, веса и метрики строки Cormorant Garamond и Golos Text (`FlowCard` `--k`-масштаб от `line-height`) — *не проверены*.
- Что делать с литералами `'Zen …'` мимо токенов (43 файла по CI §5 №10).

## 10. Что нарисовать (артборды)
T3-стиль (макет не нужен): снимки «до/после» шрифтов. **Волна 1:** артбордов нет.

## 11. Данные для макета
Не требуется (шрифтовая смена); «до» — любые снимки профиля `mockups`.
