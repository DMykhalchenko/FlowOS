# MAUI Discovery Report — оценка затрат на реализацию

Дата: 2026-06-16  
Метод: grep + чтение src/, tests/, docs/; факты из живого кода. Ничего не изменено.

---

## РЕШЕНИЕ ВЛАДЕЛЬЦА (2026-06-16): MAUI отложен / не делаем сейчас

Нативное приложение (MAUI) **не берётся в работу на текущем этапе.** Разбор показал, что
«мобильное — мастхэв» ≠ «нативное приложение — мастхэв»: мобильный опыт уже частично есть
(mobile-first web, breakpoint <760px), а нативное стоит 16–24 недели, из которых 70–75% —
перестройка UI ради того, что PWA даёт дешевле. Аппаратных причин для натива в MVP (NFC-
presence, store-дистрибуция) на сегодня не зафиксировано как обязательных.

Что это решение НЕ отменяет (полезно при любом канале — web, PWA, будущий MAUI, Telegram,
сторонние интеграции), но и НЕ обязывает делать сейчас:
- JWT token endpoint (OpenIddict `/connect/token`) + bearer middleware — НЕ реализовано.
- OpenAPI (`AddOpenApi()` + Scalar) — НЕ реализовано.
Эти два — кандидаты «сделать рано», когда понадобится любой не-Blazor канал. Сейчас не блокеры.

Backend (domain/application/infra) переносим на ~100% — поэтому откладывание натива ничего
не теряет: фундамент годен для любого будущего канала. Отчёт ниже сохранён как справочный.

---

## 1. UI-слой — инвентарь

**Razor-компоненты:** 78 файлов
- **Pages (~40):** Admin (Bookings, CRM, Attendance, Schedule, Content, Memberships, Payments, Shop, Notifications, Settings, Gamification); Student/Public (Booking, Memberships, History, Dashboard); Account (SignIn, Register, ForgotPassword, ResetPassword, VerifyEmail, SecuritySettings, SignOut); Practitioner (Profile, Schedule, Spaces, Collaborations, TrustLedger); Errors
- **Shared/Layout (~30):** FlowButton, FlowField, FlowInput, FlowForm, FlowSelect, FlowCheckbox, FlowDataGrid, FlowSlotPicker, FlowClientPicker, FlowProductPicker, FlowLanguageSwitcher, FlowThemeSwitch, FlowIcon, FlowSpinner, FlowSkeleton, FlowLoadingScreen, MainLayout, AccountLayout, LandingLayout, и др.
- **Navigation:** Routes, App root

**JavaScript interop:** минимальный — 2 файла
- `app.js` — переключение видимости пароля (delegated click, CSP-safe)
- `theme.js` — dark/light тема через localStorage
- `IJSRuntime` вызовов в `.razor` файлах не найдено

**Blazor-паттерны, блокирующие перенос в MAUI:**
- `@rendermode="InteractiveServer"` везде — circuit dependency
- `NavigationManager` в ~20+ страницах (клиентская маршрутизация)
- `AuthorizeView` + `CascadingAuthenticationState` (Blazor auth state provider)
- `Radzen.Blazor` компоненты (RadzenDatePicker, RadzenDropdown, и др.) — аналогов в MAUI нет

**CSS:** 104 файла
- Фреймворк: кастомная washi design system (нет Bootstrap, Tailwind, Material)
- Сложность: средняя — token-система (`--sp-*`, `--r-*`, `--paper-*`, `--on-*`), mobile-first (breakpoint `<760px`: icon rail + drawer nav), CSS Grid, SVG noise overlay
- Глобальный: `app.css` (~1590 строк), `radzen-theme.css`, `FlowOS.Web.styles.css` (scoped)

**NuGet-пакеты Web-проекта:**
```
Bogus · Npgsql · Microsoft.AspNetCore.Authentication.JwtBearer
Microsoft.EntityFrameworkCore.Design
Microsoft.Extensions.Diagnostics.HealthChecks.EntityFrameworkCore
OpenTelemetry.Exporter.OpenTelemetryProtocol
OpenTelemetry.Extensions.Hosting
OpenTelemetry.Instrumentation.AspNetCore / Http / Runtime
Radzen.Blazor · Serilog.AspNetCore · Serilog.Sinks.OpenTelemetry
```

---

## 2. Application-слой — переносимость

**Зависимости хендлеров:** интерфейсные (repository pattern)
- Пример: `CreateBookingHandler` → `IBookingRepository`, `IMembershipValidationPort?` (опциональный cross-module порт)
- `IHttpContextAccessor`, `HttpContext`, `IWebHostEnvironment` — не найдены ни в одном handler'е
- TenantId передаётся явно в command/query-записях; ambient HttpContext не используется

**CQRS:** да — Wolverine-based, без explicit mediator
- Commands: ~50+; Queries: ~60+ (итого ~110 типов, 16 модулей)
- Хендлеры вызываются напрямую из DI; нет MediatR

**Вывод:** Application-слой полностью portable. Переносится без изменений.

---

## 3. Domain-слой — переносимость

**Web/infra-зависимости:** НОЛЬ — подтверждено

- Агрегаты — plain `sealed class` / `record`; domain events — `sealed record`
- Value objects: `ClientId`, `SlotId`, `TenantId`, `Email` — из `BuildingBlocks.Domain`, platform-independent
- Все агрегаты реализуют `ITenantOwned` (shared kernel primitive)
- Коллекции событий (`_events`) — private lists; никакой инфраструктуры

**Вывод:** Domain-слой portable без изменений.

---

## 4. Infrastructure — зависимость от платформы

**EF-провайдер:** Npgsql (PostgreSQL)
- Один DbContext на модуль; repositories реализуют application-интерфейсы

**Web-host в infrastructure:** НОЛЬ в модульных Infrastructure-слоях
- Только `Program.cs` (composition root): middleware-регистрация, service-конфигурация
- Extension methods вида `AddBookingInfrastructure(IConfiguration)` — parameterized by config, not by `IApplicationBuilder`

**Tenant resolution:**
- Claim-based: `TenantId` из `ClaimsPrincipal` (claim type `"tenant_id"`)
- `TenantIdEnricherMiddleware` — добавляет TenantId в Serilog LogContext
- `ScopedTenantContextAccessor` — `AsyncLocal<ImmutableStack<TenantScope>>` для scoped контекста
- **Portable:** AsyncLocal + claim-based → работает в MAUI без изменений при bearer-auth

---

## 5. Auth

**Механизм:** ASP.NET Core Identity + OpenIddict + OAuth2/OIDC
- Local credentials: registration/login через identity endpoints
- Social: Google, Facebook (OAuth2 challenge/callback endpoints)
- Session: Cookie-based для Blazor Server

**Совместимость с мобильным:** частично
- Endpoint-инфраструктура OAuth2 есть: `/account/google-challenge`, `/account/google-callback`, `/account/facebook-challenge`, `/account/facebook-callback`
- Но ответ — `HttpContext.SignInAsync()` + cookie redirect; нужен bearer JWT для mobile
- `Microsoft.AspNetCore.Authentication.JwtBearer` уже в зависимостях Web-проекта — DI-обвязка нужна, не архитектурный сдвиг
- OpenIddict есть, но `/connect/token` endpoint не зарегистрирован

**Current user resolution:**
- Blazor: `AuthorizeView` + `CascadingAuthenticationState` + `ClaimsPrincipal` из DI
- Endpoints: `ClaimsPrincipal user` parameter

**Для MAUI:** нужен JWT-issuing endpoint + bearer token validation.

---

## 6. Real-time / Connectivity

**SignalR circuit:** не используется в бизнес-логике
- Нет `HubConnection`, `CircuitHandler`, circuit-dependent handlers
- Нет push-уведомлений с сервера на клиент

**Business logic circuit-coupled:** НЕТ

**SSR:** да — `InteractiveServer` везде
- Все страницы требуют persistent connection (Blazor circuit)
- Для MAUI это не проблема: UI полностью перестраивается; backend остаётся stateless

---

## 7. API-поверхность

**Существующие REST endpoints:** 22+ endpoint-группы в `src/Web/`

| Группа | Методы |
|--------|--------|
| Account | login, logout, register, forgot/reset password, verify-email, social OAuth callbacks |
| Booking | GET list, POST create, DELETE, GET by slot |
| CRM | GET list, POST create, GET by id, DELETE |
| Schedule | GET slots, POST slot, PATCH status |
| Attendance | GET list, POST mark |
| Memberships | GET list, POST create, DELETE |
| Payments | GET list, POST create |
| Shop | GET products, POST order |
| Practitioner | GET profile, POST collaborate, GET calendar, GET trust-ledger |
| ContentHub | GET pages, POST page |
| LearningPaths | GET programs, POST enroll |
| Gamification | GET achievements |
| Notifications | GET list, POST mark-read |
| GDPR | POST export, POST erase |
| Badges | GET health, GET coverage, GET milestone |
| Culture | GET/POST language setting |

**OpenAPI:** НЕ реализован
- `AddOpenApi()` и `/swagger` в `Program.cs` не зарегистрированы
- `stack.md` называет "OpenAPI + Scalar" как approved tech — не реализовано

**API Auth:** JWT-инфраструктура готова, bearer endpoint нет
- `JwtBearer` в зависимостях; OpenIddict настроен; `/connect/token` не зарегистрирован

---

## 8. Документы / ADRs по мобильной теме

**`docs/product/stack.md`** — нативный кандидат:
```
Native App:
- .NET MAUI
- Flutter

Backend requirements:
- REST/JSON APIs · OpenAPI documentation · token authentication
- refresh tokens · deep links · push notification abstraction later
```

**`mvp-scope.md`** — явно отложено:
```
Deferred: native mobile application implementation
```

**`docs/architecture/api-versioning.md`:**
> "mobile clients need stable contracts and predictable deprecation windows"

**`docs/architecture/backend-capability-architecture.md`:**
> "PWA/mobile remain future channel variants" (after Telegram adapter)

**UI docs (mobile Web, не нативный app):**
- `docs/ui/mobile-navigation.md` — icon rail + drawer pattern для `<760px`
- `docs/ui/mobile-pwa-experience.md` — PWA install, manifest, offline, push readiness

**ADR по MAUI:** не существует

**Вывод:** MAUI явно назван как нативный кандидат в stack.md; в MVP отложен; текущая мобильная стратегия — PWA.

---

## Оценка затрат

### Переносится без изменений

| Компонент | Объём |
|-----------|-------|
| Domain-слой (все 16 модулей) | ~100% |
| Application-слой (handlers, commands, queries) | ~100% |
| EF Core + repositories + migrations | ~100% |
| Tenant-resolution (AsyncLocal + claims) | ~100% |
| Бизнес-правила, валидация | ~100% |

### Требует адаптации

| Задача | Усилия |
|--------|--------|
| JWT token endpoint + bearer auth (OpenIddict `/connect/token`, bearer middleware) | Малые (1–2 нед.) |
| OpenAPI / Swagger (`AddOpenApi()`, Scalar) | Малые (0.5–1 нед.) |
| API client library для MAUI (NSwag codegen + DTO + retry/refresh) | Средние (2–3 нед.) |
| Тема/стили: washi CSS tokens → MAUI ResourceDictionary / XAML styles | Малые (1–2 нед.) |
| Навигация: NavigationManager + Blazor routing → MAUI Shell + deep links | Средние (3–5 нед.) |

### Нужно строить с нуля

| Задача | Усилие |
|--------|--------|
| **UI rebuild:** 78 Blazor → MAUI controls (Button, Entry, CollectionView, DatePicker, Grid, Form…) | **Большие (8–12 нед.)** |
| MAUI client project setup (App.xaml, Shell, lifecycle, DI, error handling) | Средние (4–6 нед.) |
| Замена Radzen-компонентов (DataGrid, DatePicker) — нет MAUI-эквивалентов | Средние (2–4 нед. с UI-китом или 4–6 нед. без) |
| Offline/sync слой (SQLite, sync, conflict resolution) | Большие (3–4 нед.) — **не нужен для MVP** |

### Риски / блокеры

| Риск | Митигация |
|------|-----------|
| Radzen → MAUI: нет прямых аналогов для DataGrid, advanced datepicker | Telerik MAUI или Syncfusion MAUI (коммерческие) — выбор UI-кита до старта |
| JWT endpoint не реализован — блокирует API-first разработку | DI-обвязка, не архитектурный сдвиг; 1–2 нед. |
| OpenAPI не сгенерирован — блокирует NSwag codegen для MAUI client | `AddOpenApi()` в Program.cs; ~0.5 нед. |
| Отсутствие student-как-platform-actor (из M7-discovery) | Blocker для student feed в MAUI; не для admin flows |
| MAUI-опыт команды: отсутствие → +2–4 нед. ramp-up | |

---

## Итоговая оценка

### **L (Large) — 16–24 недели (4–6 месяцев) для MVP MAUI**

| Фаза | Задачи | Недели |
|------|--------|--------|
| Backend API (JWT, OpenAPI, API client) | Малые/средние | 3–5 |
| MAUI client setup + navigation + shell | Средние | 4–6 |
| UI rebuild (78 компонентов) | Большие | 8–12 |
| QA + тестирование + рефайнмент | Малые | 2–3 |
| **Итого** | | **17–26** |

**Распределение усилий:**
- Backend (JWT, OpenAPI, API адаптация): ~15–20%
- UI/frontend (Blazor → MAUI, стили, навигация): ~70–75%
- QA: ~10–15%

**Что может ускорить до M (12–16 нед.):**
- Взять только client/student flows в MVP (отрезать admin-панель)
- Использовать CommunityToolkit.Maui + open-source controls вместо Radzen-аналогов
- Дизайн mobile-first Web (washi) как прямой mockup для MAUI

**Что может сдвинуть до XL (24–32 нед.):**
- Offline-first архитектура (sync, кэш, конфликты)
- Глубокая платформенная интеграция (push, location, camera)
- Кастомные сложные контролы (calendar, roster view)
- Нет MAUI-опыта в команде

---

## Рекомендации (справочно; решение — отложить, см. вердикт вверху)

1. **JWT + OpenAPI** (1–3 нед.) — разблокирует любой не-Blazor канал; делать, когда канал понадобится.
2. **Выбрать UI-кит до старта** натива — Telerik / Syncfusion / DIY.
3. **PWA раньше MAUI** — `mobile-pwa-experience.md`; ~6–8 нед. vs 16–24; та же кодовая база.
4. **Domain + Application — без блокеров**, reusable при любом канале.
5. **Slice, не full rewrite** — начинать с одного модуля end-to-end.
