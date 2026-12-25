# Мейлстоун «.NET 11 и нативная оболочка (Blazor Hybrid)» — план эпиков и задач

Trace ID: TRC-PLAN-NET11-HYBRID-001
Статус: **предложение на ратификацию владельцем** — план, по которому заводятся задачи; ничего в GitHub не создаётся до одобрения.
Дата замеров: 2026-11-27, ветка `main` на `73148fd38`. Автор: Tesseract (по запросу Данила в командном чате 2026-11-27).
Связано: [`docs/architecture/stack.md`](../architecture/stack.md) («Native App» и «Not Approved By Default»), [ADR-0028](../adr/0028-public-api-and-install-consent-protocol.md), [ADR-0031](../adr/0031-offline-snapshot-of-own-data-in-indexeddb.md), эпик #11147 (аудит сборки и net11-готовности, 2026-11-22), #11377 (корень композиции `Program.cs`).

Каждое утверждение ниже помечено: **измерено** (команда или чтение файла в этой сессии), **источник** (статья из списка владельца) или **гипотеза** (то, что надо проверить первой задачей). Что не прочитано — названо в §10.

## 1. Что просит владелец

Мейлстоун и три эпика:

1. **UI в Razor Class Library.** Зависимости от платформы спрятать за интерфейсами с реализациями для веба и для нативной оболочки.
2. **Переход на .NET 11** с реализацией открывшихся возможностей: обработка, тестирование, локализация и прочее.
3. **Оболочка Blazor Hybrid** (MAUI + BlazorWebView).

Порядок зависимостей: эпик 3 нуждается в эпике 2 (MAUI на CoreCLR существует только в net11) и в эпике 1 (оболочке нечего показывать, пока UI лежит внутри веб-хоста). Эпики 1 и 2 независимы и идут параллельно.

## 2. Короткий вывод

- **Осуществимо, и препятствие не там, где ждут.** Слои Domain и Application модулей **не тянут инфраструктуру**: проверено у Scheduling, Payments, Platform — единственный пакет `Microsoft.Extensions.Logging.Abstractions`. Их можно везти в MAUI-приложение. Настоящая стена — **172 интерфейса `I*Client` в `FlowOS.Web`, реализованные внутри процесса** (прямо над обработчиками и БД). В Blazor Server это работало, потому что компонент и БД живут в одном процессе; на телефоне БД нет.
- **Поэтому выбор данных — первое решение мейлстоуна** (§5, вопрос В1): либо у каждого интерфейса появляется HTTP-реализация поверх API первой стороны, либо оболочка остаётся тонкой (веб-вью на живой сайт) и «Hybrid» теряет смысл. Рекомендация — первый вариант, срезами по сценариям, начиная со сценариев студента.
- **Переход на .NET 11 уже подготовлен**: TFM вынесен в `Directory.Build.props` (`FlowOsTfm`), SDK 11.0.100 стоит на этом хосте, найдены и описаны поломки (аудит #11147). Эпик 2 в основном **продолжает уже заведённые задачи** #11150–#11153 и #11160, а не создаёт их заново.
- **Два запрета в репозитории надо снять решением владельца до первой строки мейлстоуна**: «native mobile app» стоит в «Not Approved By Default» (`stack.md`, `AGENTS.md` → *Forbidden Without Explicit Approval*), а ADR-0028 прямо говорит «No public (browser/native) clients in v1». Оба — защищённое ядро; правка требует `core-edit:ok` владельца (§5, В2 и В3).

## 3. Материалы владельца — что в них и что из этого нам нужно

| Материал | Факты (источник) | Что берём |
|---|---|---|
| MAUI → CoreCLR | CoreCLR — runtime по умолчанию для MAUI Android, iOS, Mac Catalyst с .NET 11 Preview 4; в Preview 6 — единственный. GA — ноябрь 2026. Blazor WebAssembly остаётся на Mono. Из .NET 11 убраны Android x86 и API ≤ 23. Откат: `<UseMonoRuntime>true</UseMonoRuntime>` (в Preview 6 свойство убрано). Старт: iOS/Mac Catalyst быстрее Mono, Android в пределах 10 %; в больших Android-приложениях сообщали о росте размера и старта. Hot Reload и отладчик на мобильных «молодые» | Оболочку строим **только на net11 + CoreCLR**; мерим старт и размер на физических устройствах против базовой линии; Android API ≥ 24; сторонние библиотеки на рефлексии/`Reflection.Emit` — риск (§8, Р5) |
| CoreCLR progress и таймлайн Mono | Конкретной даты конца Mono нет; Android arm32 ждали к Preview 7; NativeAOT на Android — ранние заделы | Не планировать на arm32 и NativeAOT; следить за релиз-нотами |
| Минимальные API: async-валидация | `AsyncValidationAttribute`, `IAsyncValidatableObject`; включение — `AddValidation()` (как в .NET 10); правила идут параллельно и без порядка; `DbContext` не потокобезопасен → `IDbContextFactory`; генератор исходников должен видеть сборку с моделями | Кандидат для проверок «занят ли телефон/slug/код» в формах и API первой стороны (§6.2, П6) |
| Union-типы C# 15 в Minimal API | `union Meal(A, B)`; ответы сериализуются как активный case без `$type`; в теле запроса нужен структурный классификатор; OpenAPI `anyOf`; только JSON | Кандидат для DTO ответов API (результат «записан / очередь / отказ с причиной») — **экспериментально**, §6.2, П9 |
| Локализация сообщений валидации | `AddLocalization()` + `AddValidation()`; ключи `{Type}_{Member}_{Attr}_Error` → `{Type}_{Attr}_Error` → `{Attr}_Error`; `[Display(Name)]` как ключ; `LocalizerProvider` на общий ресурс; пропавший ключ молча падает на английский; `ErrorMessageResourceType` новым конвейером игнорируется | Подробно — §6.4: у нас 20 ключей в `ValidationMessages` и 11 файлов с `ErrorMessageResourceType`; перевод на новый конвейер — маленькая задача, но не механическая |
| Чистая регистрация эндпоинтов | Статический класс + расширение `IEndpointRouteBuilder`, вызываемое из `Program.cs`, работает и на `MapGroup()`; без рефлексии | Прямо в одну линию с #11377: в `Program.cs` 2186 строк и 724 регистрации сервисов; **72 файла с `MapGet/MapPost/MapGroup`** (§6.2, П5) |
| Runtime .NET 11 | Runtime Async (`<Features>runtime-async=on</Features>`; библиотеки уже собраны с ним); новая минимальная аппаратная база x86-64-v2 и ARM64+LSE на Windows; R2R-специализация `Comparer<T>.Default`; `Guid.NewGuid()` на Linux быстрее на ≈12 %; WebAssembly: WebCIL, CoreCLR-on-WASM; кэшированная диспетчеризация интерфейсов на iOS — до 200× | Runtime Async — проверить на нашем стеке (EF, Blazor) отдельным замером; новая аппаратная база — **проверить хосты staging и prod до деплоя** (§8, Р6); iOS-диспетчеризация помогает оболочке даром |
| Библиотеки .NET 11 | `ValidationAttribute.FormatMessage` (локализуемые шаблоны), асинхронная валидация DataAnnotations, `HybridCache` с опциями в фабрике, `[LoggerMessage]` на generic-методах, `ChangeToken.OnChange` с `Func<Task>`, LINQ `LeftJoin/RightJoin`, `EqualityComparer<T>.Create(keySelector)`, JSON: JSONL, `GetTypeInfo<T>()`, union-поддержка. **Ломающее:** преобразования `double→decimal` и `BigInteger` теперь округляются правильно, **переключателя нет**; `Deflate/GZip` всегда пишут заголовок; `IStartupValidator` устарел → `IAsyncStartupValidator` | Деньги: проверить места, где `double` превращается в `decimal` (платежи, цены в копейках) **до** перехода (§6.2, П1); остальное — по списку §6 |
| SDK .NET 11 | `dotnet test` на Microsoft.Testing.Platform: `--maximum-failed-tests`, `--timeout`, `--results-directory-layout per-module`, `--no-dependencies`; `dotnet test` для Android/iOS/macOS/Mac Catalyst (шаблоны `androidtest`, `iostest`); шаблон xUnit v3 на MTP; экспериментальный «affected tests»; MSBuild-сервер включён по умолчанию; быстрее wildcard-вычисление (−10–13 %); контейнеры: Podman multi-arch, воспроизводимый digest через `SOURCE_DATE_EPOCH`; `dotnet watch` для MAUI | Тесты: переезд на MTP и xUnit v3 (в `Directory.Packages.props` сейчас xunit 2.9.3), возможность сократить гейт ≈16,5 мин (аудит #11147) «affected tests»; оболочку тестируем `dotnet test` на устройстве |

**Дочитано 2026-11-27 (после первой версии плана).** Хвост страницы Libraries — это только сеть (TLS, сжатие запросов, DNS, QUIC, метрики HTTP); о тестировании, времени, ICU и ресурсах там **нет ничего**; по локализации страница даёт только `ValidationAttribute.FormatMessage(template, displayName)` и культурно-зависимые перегрузки `Rune`/`Char.Equals(…, StringComparison)`/`TextInfo.ToUpper(Rune)`. Хвост релиз-нот ASP.NET Core 11 — Kestrel и TLS (`ITlsHandshakeFeature.Exception`, `UseTlsClientHelloListener`), `Vary: Accept-Encoding` у сжатия, **runtime-async в общих библиотеках ASP.NET Core на net11**, точный `Retry-After` у `FixedWindowRateLimiter` (у нас ограничитель по тенанту в `SecurityExtensions`), таймаут заголовков трейлеров; раздела про Hybrid и локализацию там нет. Дополнительно прочитаны статьи Microsoft «Validation in ASP.NET Core» и «Blazor globalization and localization» для net11 — на них опирается §6.4.

| EF Core 11 и Npgsql 11 (добавлено 2026-11-27 по просьбе владельца) | см. §6.6 — отдельный раздел про базу данных: что ломается, что улучшается, что не про нас | §6.6 |

### Что нового в ASP.NET Core 11 для нашего приложения (источник)

Blazor Hybrid-раздел релиз-нот **пуст** — «заметки появятся вместе с превью». Для Blazor Server/Web: `DisplayName<T>`, `BasePath`, `CacheView` (кэш поддерева при статическом SSR), TempData и Session для статического SSR, **серверная пауза circuit** и **авто-пауза на неактивной вкладке** (пакет `AutoPause`, по умолчанию 2 мин), **обновление аутентификации в circuit без переподключения**, `Virtualize` с `AnchorMode` и `ScrollToItemAsync` (ленты, чаты), QuickGrid с URL-состоянием, SignalR-**refresh токена без разрыва**, async-валидация в `EditForm`, OpenAPI 3.2 по умолчанию, Zstandard по умолчанию, `[ShortCircuit]`. Ломающее: антифорджери SSR уезжает в middleware, `Virtualize.OverscanCount` 3→15, `Microsoft.AspNetCore.Grpc.Swagger` устарел.

## 4. Исходные данные по коду (измерено)

| Показатель | Значение |
|---|---:|
| Проектов `.csproj` | 135 (модулей: 60; unit: 47; integration: 19) |
| TFM / SDK | `net10.0` через `FlowOsTfm` в `Directory.Build.props`; `global.json` 10.0.300, `rollForward: disable`; на хосте разработки есть и 11.0.100 |
| `.razor` в `FlowOS.Web` | 533 (страниц с `@page` — 153; со scoped-CSS — 414 файлов `.razor.css`) |
| `.cs` в `FlowOS.Web` | 1 278 |
| `@inject` в компонентах | 1 873 строки; самые частые: `IStringLocalizer<…>` (217+173+142), `NavigationManager` (186), `ShellDockState` (71+13), `IJSRuntime` (61), `StudioTime` (102), `IReleaseFlagGate` (46) |
| Интерфейсов `I*Client` в Web | 172; уникальных `I*Client`, вшитых в компоненты — 190 строк `@inject` |
| `.razor` с типами `FlowOS.Modules.*` | 199 из 533 (Platform ≈106 ссылок, Scheduling 77, Payments 70, Practitioner 42) |
| Прямой доступ к HTTP-контексту из компонентов | 9 `.razor` (`App.razor`, `SignInPage`, `ForgotPasswordPage`, `VerifyEmailPage`, `InvitePage`, `TelegramSignInWaitingPage`, `BookingPage`, `VenuelessBookingPage`, `ServerErrorPage`); `IHttpContextAccessor` ещё в 4 файлах |
| JS | 70 файлов в `wwwroot/js` (488 КБ); `IJSRuntime` в 68 `.razor` и 6 `.cs` |
| Radzen | 57 `.razor` |
| Режим рендера | только Interactive Server (`AddInteractiveServerComponents`), WebAssembly не используется; `[PersistentState]` в 3 файлах |
| Авторизация | `AuthorizeView` / `[Authorize]` в 78 `.razor`; куки Identity, OpenIddict в стеке |
| `Program.cs` | 2 186 строк, 724 регистрации сервисов; 72 файла с эндпоинтами |
| Ресурсы | `SharedResource`, `PublicResource`, `AdminResource`, `StudioConditionsResource`, `ValidationMessages` — каждый в двух языках |
| Тесты | Component (bUnit) 998 `.cs`; Unit 47 проектов / 1 290 `.cs`; Integration 19 проектов; Architecture 259; UI/E2E (Playwright) 43 |
| Образ | `sdk:10.0.300` → `aspnet:10.0`; один контейнер `web`, без балансировщика (circuit привязан к процессу) |

Чего **нет**: никакого документа про нативную оболочку, кроме абзаца «Native candidates: .NET MAUI / Flutter» в `stack.md`; API первой стороны с токенами (ADR-0028 — «Proposed», для сторонних приложений).

## 5. Решения, которые принадлежат владельцу

**Решено 2026-12-22 (DEC-438): В1, В2, В3, В4 (Android первым, iOS после), В7.** В5 и В6 владелец отложил.

| № | Вопрос | Моё значение по умолчанию (действую, пока нет ответа) | Почему важно |
|---|---|---|---|
| В1 | Откуда оболочка берёт данные: HTTP-реализации `I*Client` поверх API первой стороны (**рекомендую**) или тонкий веб-вью на живой сайт | HTTP-реализации, срезами по сценариям студента | Определяет размер эпика 3 в разы; тонкий веб-вью — другой продукт (PWA в обёртке), а не Hybrid |
| В2 | Снятие запрета «native mobile app» в `stack.md` и `AGENTS.md` → *Forbidden Without Explicit Approval* | считать просьбу Данила 2026-11-27 основанием; правка текста — по `core-edit:ok` | Защищённое ядро; без записи следующий агент будет вправе отказать |
| В3 | Аутентификация первой стороны: ADR-0028 исключает «public (browser/native) clients in v1». Нужен новый ADR — OAuth code + PKCE как **публичный** клиент, хранение refresh-токена в защищённом хранилище устройства, ротация, отзыв | новый ADR-0032 в эпике 3, до кода | Любой токен в приложении — необратимый протокол (формат, срок, отзыв) |
| В4 | Платформы оболочки: Android, iOS, Mac Catalyst, Windows | Android + iOS; остальное — после | iOS-сборка требует macOS-раннера и аккаунта разработчика Apple — деньги и учётка владельца |
| В5 | Распространение: App Store и Google Play, учётные записи, юрлицо-издатель, политика отзывов | вне плана агента, нужен владелец | Магазины ревьюят приложение; недели ожидания |
| В6 | Где собирать мобильные сборки (GitHub Actions macOS-раннеры дороже Ubicloud; флот build-nodes на паузе, #4951) | собирать в отдельном workflow по расписанию и по тегу, **не** в PR-гейте | Минуты — решение владельца (так же, как для nightly в #11147) |
| В7 | Целевая версия: net11 — STS; по замеру аудита #11147 его поддержка кончается **в тот же день, что у net10 LTS (2028-11-14)** — **перепроверить по `release-metadata` до старта**. Прод остаётся на net10 до решения | прод на net11 не переводим в рамках мейлстоуна; канарейка и оболочка — да | Мейлстоун не продлевает срок жизни прода; его смысл — сводить долг и открыть оболочку |

## 6. Эпики

Оценки — S ≈ до 1 дня агента, M ≈ 2–4 дня, L ≈ неделя и больше (грубо, по масштабу правки, не по замеру). Каждый эпик по правилам репозитория идёт **слоями одного PR-стека на задачу** (`AGENTS.md` → *A task is finished by its PR, or by layers*), а не дробится на мелкие issues ради маленьких PR.

### Эпик 1 — UI в Razor Class Library, платформа за интерфейсами

**Цель.** `FlowOS.Web.UI` (RCL) содержит компоненты, страницы, макеты, scoped-CSS, статику и ресурсы; `FlowOS.Web` остаётся хостом: корень композиции, эндпоинты, серверные реализации платформенных интерфейсов. Оболочка (эпик 3) подключает тот же RCL и подставляет свои реализации.

**Вне эпика:** смена внешнего вида (любой пиксель — по доскам `docs/ui/redesign/`, гейт `board-gate`), перенос бизнес-логики, смена режима рендера веба.

**Критерии приёмки.** Веб ведёт себя как прежде (Component-тесты (10 190 по замеру аудита) проходят, E2E на staging зелёный); `FlowOS.Web.UI` не ссылается на `Microsoft.AspNetCore.Http` и `*.Infrastructure`; архитектурный тест это держит; ни одного прямого `HttpContext` в RCL.

| № | Задача | Содержание и «готово» | Размер | Зависит |
|---|---|---|---|---|
| 1.1 | **Инвентаризация связности** | Таблица из ≈190 injected клиентов и 68 JS-интероп-файлов: (а) чистый UI-сервис (`ShellDockState`, `StudioTime`), (б) платформа (куки, `HttpContext`, `IPublicOrigin`, JS), (в) данные (`I*Client`). Для (в) — какие типы модулей торчат в сигнатурах. Артефакт — `docs/architecture/ui-rcl-inventory.md` и запрос, который его пересчитывает | M | — |
| 1.2 | **ADR границы UI/хоста** | Что в RCL, что в хосте; сборка `FlowOS.Web.Contracts` (интерфейсы клиентов и DTO) против ссылки RCL на `*.Application`; **факт**: Domain/Application модулей без инфраструктуры (кроме `Platform.Domain`: `FrameworkReference Microsoft.AspNetCore.App`, см. ADR-0033), значит ссылка RCL на них допустима и везётся в MAUI — архитектурный тест запрещает её только для `*.Infrastructure` | M | 1.1 |
| 1.3 | **Платформенные интерфейсы** | `IRequestContext` (origin, culture, user agent), `IClientStorage` (куки/localStorage/SecureStorage), `IThemePreference` (сейчас `ThemeCookie.cs`), `IExternalNavigator` (внешние ссылки, deep links), `IShareService`, `IPushRegistration`. Реализация веба — текущий код; реализации оболочки — эпик 3. Девять компонентов с `HttpContext` переводятся на них; **готово** = `grep HttpContext` в `Components/**` пуст, кроме хоста | L | 1.2 |
| 1.4 | **JS-интероп как модули** | 70 файлов: что нужно в оболочке (календарь, свайпы, фокус) и что только вебу (GTM, баннер cookie, install-prompt, service worker). Веб-only уходит в хост; общее лежит как ES-модули статических веб-ресурсов RCL. 6 `.cs` с `IJSRuntime` — за интерфейсы. Из аудита: 92 предупреждения `BL0016` (JS без try/catch) закрываются здесь же | L | 1.2 |
| 1.5 | **Выделение `Program.cs`** | Продолжение #11377: регистрации модулей — в `Add<Module>Web()`; эндпоинты — расширениями `IEndpointRouteBuilder` (источник: статья про чистую регистрацию). Это условие того, что RCL можно подключить из двух хостов | L | — |
| 1.6 | **Перенос статического каркаса** | `Routes.razor` и страницы — в RCL; хост подключает через `AdditionalAssemblies`; `App.razor` (документ, CSP, мета) остаётся в хосте, оболочке — свой `index.html`. Scoped-CSS (414 файлов) и `wwwroot/css` едут как статические ресурсы RCL; `ScopedCssRenderGuard` читает путь из TFM (в #11150) | L | 1.2 |
| 1.7 | **Перенос по областям** | Стек PR по областям: сначала Shared/Layout, потом Account, Public, Student, Practitioner, Admin, Platform. Каждый PR — только перенос + `using`, ноль изменений поведения; Component-тесты переезжают рядом | L (серия) | 1.3–1.6, первый слой 1.9 |
| 1.8 | **Архитектурные тесты границы** | RCL не ссылается на `Microsoft.AspNetCore.Http`, `*.Infrastructure`, `Npgsql`, `EF Core`; в `Components/**` нет `HttpContext`; список исключений только сжимается (храповик) | S | 1.7 |
| 1.9 | **Серверные реализации интерфейсов `I*Client`** | Остаются в хосте и регистрируются как раньше. RCL видит только интерфейсы из Contracts (1.2). **Готово** = веб собирается и проходит CI без изменений поведения. Создаёт сборку `FlowOS.Web.Contracts` и идёт слоями вместе с 1.7: интерфейсы области переезжают в PR, который переносит область ([ADR-0033](../adr/0033-ui-host-boundary-razor-class-library-and-web-contracts.md)) | M | 1.2 |

**Риски эпика** (общий реестр — §8: Р1, Р2). Радиус изменений — ≈533 файла и параллельная работа над UI: перенос идёт по областям, на `main` каждый PR зелёный. `board-gate` и другие хуки привязаны к пути `src/Web/**`: нужен ответ, как они узнают RCL (задача в flowos-ops до 1.7). Scoped-CSS: порядок подключения стилей должен остаться прежним (проверить 390 и 1440 px, обе темы).

### Эпик 2 — .NET 11 и использование открывшихся возможностей

**Цель.** Решение «вся кодовая база собирается и проходит все тесты на `net11.0`» подтверждено ночной канарейкой; найденные поломки исправлены; выбранные возможности .NET 11 включены там, где они что-то дают. Прод остаётся на net10, пока владелец не решит иначе (В7).

**Критерии приёмки.** Канарейка зелёная семь дней подряд; `dotnet test` на net11 даёт то же число тестов, что на net10 (разница объяснена); ни одного нового `#pragma warning disable` ради net11; список возможностей из таблицы 6.2 — каждая «включена», «отложена с причиной» или «отклонена с причиной».

#### 6.1 Основа — уже заведено, берём как слой 1 эпика

| Issue | Что | Состояние на 2026-11-27 |
|---|---|---|
| #11150 | TFM в `Directory.Build.props`, гард без литерала `net10.0` | открыт, PR #11300 |
| #11151 | убрать лишние `PackageReference` (NU1510, 52 шт.), заменить устаревшие `ExecuteSqlInterpolatedAsync` (24) и `EditContext.Validate()` (19) | открыт |
| #11152 | разбор ≈390 предупреждений (`BL0012` 147, `BL0016` 92, `CS0618` 44, `CA2026` 44 …) | открыт |
| #11153 | passkeys Identity 11 (`Aaguid`, нужна миграция — **подтверждено аудитом**) и EF `MigrationsNotFound` | открыт |
| #11160 | ночная канарейка net11 без блокировки | открыт |

Эти пять **перепривязываются под эпик 2** (родитель меняется, номера остаются); аудит замеров лежит в первом комментарии #11147 и не дублируется.

#### 6.2 Новое — возможности .NET 11

| № | Задача | Источник | Решение, которое надо принять | Размер |
|---|---|---|---|---|
| П1 | **Деньги и округление.** Найти все преобразования `double → decimal` и `BigInteger → …` в платежах, ценах, копейках, налогах; тест на фиксированных значениях до и после | библиотеки: «correctly rounded, no switch» | обязательно до любого деплоя net11 | M |
| П2 | **Аппаратная база** x86-64-v2 / ARM64+LSE: проверить CPU хостов staging и prod (`/proc/cpuinfo`, только чтение) и build-узлов | runtime | обязательно до деплоя; результат — в `docs` | S |
| П3 | **Runtime Async** на Web: замер throughput/размера/трасс с `runtime-async=on` на staging-подобной нагрузке (`scripts/load/http-load.sh`, ни разу не запускался на staging — аудит) | runtime | включить / отложить по числам | M |
| П4 | **Circuit**: авто-пауза неактивной вкладки (пакет `AutoPause`), пауза circuit при деплое, **обновление `ClaimsPrincipal` без переподключения** — у нас один контейнер и деплой на каждый merge | ASP.NET 11 | включить по флагу релиза; интересно именно для деплоя без обрыва вкладок | M |
| П5 | **Эндпоинты расширениями** + `[ShortCircuit]` для статики/health + Zstandard по умолчанию | статья, ASP.NET 11 | вместе с 1.5 | S |
| П6 | **Async-валидация в формах** (`AsyncValidationAttribute` в `EditForm`; `EditForm` на отправке зовёт `EditContext.ValidateAsync`, а синхронный `EditContext.Validate()` в .NET 11 устарел — у нас 12 вызовов, это #11152): занятость телефона/slug/кода приглашения живёт сегодня в обработчиках | ASP.NET 11, «Validation in ASP.NET Core» | перенос проверок в модели, где это правда валидация, а не доменный инвариант (инварианты остаются в агрегатах — `AGENTS.md`); обязательное условие — модель объявлена в `.cs`, а не внутри `.razor` (см. §6.4) | M |
| П7 | **`HybridCache` с опциями в фабрике** вместо ручных кэшей (`Caching/`, `LauncherMenuCache`) | библиотеки | замена только там, где есть замер выигрыша | M |
| П8 | **`Virtualize` с `AnchorMode`** для лент и чатов (`Start`/`End`), `ScrollToItemAsync` | ASP.NET 11 | кандидат для «Актуальне» и Messenger; UI-изменение — по доскам | M |
| П9 | **Union-типы C# 15** в DTO ответов (результат записи) | статья | **экспериментально**, только если OpenAPI/клиент оболочки выигрывает; иначе отклонить | S |
| П10 | **SignalR: обновление токена без разрыва** | ASP.NET 11 | пригодится оболочке (эпик 3) — токен там короткий | S |
| П11 | **Наблюдаемость**: `[LoggerMessage]` на generic-методах, `ChangeToken.OnChange(Func<Task>)`, метрики кэша | библиотеки | по мере касания кода, отдельной задачи не требует | — |

**П1, итог аудита (#11834, 19.12):** в `src/` и `pro/` нет `BigInteger`, `Convert.ToDecimal` и `new decimal(double)`. Деньги считаются в `decimal` и целых. Единственное преобразование `double → decimal` рядом с деньгами — `(decimal)Window.TotalDays` в `SmsRunway` (окно 7 дней, значение целое); закреплено `SmsRunwayTests`, включая границу округления вниз. Остальные `(decimal)` — из целых, они точны. После перехода на net11 эти тесты должны остаться зелёными без правок.

**П2, итог проверки (#11835, 19.12):** требование .NET 11 (x86-64-v2 на x64, LSE на ARM64) выполнено. Хосты staging и prod — x86-64 с уровнем v4 (прочитано по ssh, только чтение). Build-узел, который сейчас выполняет deploy и CD (`flowos-ops-cd`), — контейнер на хосте staging, тот же процессор. Узлы `zenbook`, `DESKTOP-1B0B89L` и `flowos-dev-host` числятся `stale` и сборок не берут; перед возвратом такого узла в строй проверить его командой `/lib64/ld-linux-x86-64.so.2 --help`. Процессоры раннеров GitHub Actions не читались: ими управляет GitHub, и переход на net11 сначала проходит `ci` на них. Образов под ARM64 в репозитории нет.

**П3, итог замера (#11836, 25.12): не включать.** `main` на 38ad694d, две публикации Release (без флага и с `-p:Features=runtime-async=on` для всех проектов), локальный стенд 16 ядер в окружении Development на копии локальной базы; нагрузка — `scripts/load/http-load.sh` из flowos-ops, 8 потоков по 60 с после 20 с прогрева, порядок прогонов off, on, on, off, ошибок нет.

| | без флага (два прогона) | с флагом (два прогона) |
|---|---|---|
| `/s/demo-studio`, запросов в секунду · p95 | 181, 186 · 42,3 и 40,0 мс | 187, 186 · 40,2 и 40,7 мс |
| `/pricing` | 650, 656 · 5,9 и 5,5 мс | 662, 663 · 5,4 и 5,4 мс |
| `/` | 529, 522 · 12,8 и 13,0 мс | 530, 531 · 12,5 и 12,6 мс |
| RSS процесса после нагрузки | 627 и 618 МБ | 656 и 662 МБ |
| Сборки `FlowOS*.dll` (из них `FlowOS.Web.dll`) | 37,8 (14,2) МБ | 31,2 (10,1) МБ |
| Вся публикация | 569,1 МБ | 562,1 МБ |

Пропускная способность: +1–2 %, это разброс между одинаковыми прогонами. Память: +30–44 МБ (≈6 %) на хосте staging, который делят несколько стеков. Старт (≈9 с) и процессорное время (≈13 мин 50 с) одинаковы. Трассы (отдельная проба на том же SDK): стек исключения через цепочку `await` тот же, живой `StackTrace` после `await` короче — без кадров `AsyncTaskMethodBuilder`. **Не измерено:** staging (прогон там — решение владельца о ёмкости), интерактивные circuit и пути записи; мерились только GET с серверным рендером. Вернуться, если понадобится уменьшить образ или Microsoft включит Runtime Async по умолчанию.

**П6, слой 1 выполнен (23.12, #11839):** десять моделей форм, у которых были атрибуты валидации внутри `.razor`, вынесены в `.cs` рядом со страницей (`FlowClientPicker`, создание и правка страницы в админке и у преподавателя, товар, тарифы, инструктор, путь обучения); поведение то же, `AddValidation()` на net10 не включается. Охранный тест `ValidatedModelsLiveInCodeGuardTests` не пускает атрибут валидации обратно в `.razor`, исключений нет. Слой 2 — сами async-правила (`AsyncValidationAttribute`, `EditContext.ValidateAsync` вместо синхронного `Validate()`, перенос проверок занятости телефона, slug и кода приглашения из обработчиков в модели): API есть только в .NET 11 (в пакетах ссылок 10.0.8 его нет, в 11.0.0 есть), поэтому он ждёт смены `FlowOsTfm` по умолчанию.

**П9, итог проверки (#11842, 25.12): отклонить.** Выигрыш для OpenAPI или клиента оболочки не найден. OpenAPI в репозитории не генерируется (ни один `.csproj`/`.props` не ссылается на `Microsoft.AspNetCore.OpenApi`, Swashbuckle, NSwag или Kiota). Клиент оболочки (`HttpEventDetailClient`) различает исход записи по HTTP-статусу (201, 202, 404, 409, 400) и читает из тела один флаг (`payment_due`, `refund_kept`) — типизированное объединение в ответе ему ничего не даёт. Проба на SDK 11.0.100 (`union Outcome(Booked, Waitlisted)`, оба варианта — record): сериализуется только активный вариант без признака типа (`{"id":1}`), а обратное чтение падает с `JsonException` «ambiguous … Specify a custom type classifier», то есть клиенту понадобился бы свой классификатор по форме тела. **Не проверено:** union внутри прикладного слоя (не DTO ответа) — задача об этом не спрашивала. Вернуться, если появится OpenAPI-контракт с внешними клиентами.

**П6, слой 2 (#11839, 25.12): `ValidateAsync` взят, async-правила занятости не вводим.** Все 12 вызовов `EditContext.Validate()` заменены на `await ValidateAsync()`, подавления `CS0618` сняты; атрибуты у форм синхронные, поведение то же. Проверки занятости в модели не переносятся: телефон клиента (`CreateClientCommand` и уникальный индекс в `ClientRepository`), slug страницы, преподавателя и пространства, название шаблона и уровня — это инварианты, которые отклоняет запись. Предварительный запрос в модели был бы вторым чтением с гонкой, обработчик всё равно обязан отказать, а правила идут параллельно и требуют своего scope на каждое (ADR-0014). Показ такого отказа под полем — это словарь «ключ → поле» из D45-V7/V8, а не конвейер валидации. Живая проверка slug там, где она есть в интерфейсе (визард помещения, «Стати викладачем»), остаётся как есть. Кода приглашения, который человек вводит в форму, поиском по `.razor` не найдено.

#### 6.3 Тестирование

| № | Задача | Источник | Эффект (гипотеза до замера) |
|---|---|---|---|
| Т1 | **Microsoft.Testing.Platform** вместо VSTest: `dotnet test --maximum-failed-tests`, `--timeout`, `--results-directory-layout per-module` | SDK 11 | быстрее падать на красном, отчёты по модулям не затирают друг друга |
| Т2 | **xUnit v3** (сейчас 2.9.3, пакет объявлен устаревшим в аудите) на MTP | SDK 11 | предпосылка Т1; риск — `Xunit.SkippableFact`, bUnit 2.7.2 и расширяемость; оценка переноса — задачей-разведкой |
| Т3 | **«Affected tests»** (экспериментально, `DOTNET_CLI_ENABLE_AFFECTED_TESTS`) для PR-гейта ≈16,5 мин | SDK 11 | возможное сокращение; **не включать в гейт**, пока не измерена доля пропущенных падений на истории `main` |
| Т4 | **Тесты на устройстве**: шаблоны `androidtest`/`iostest`, `dotnet test --device` | SDK 11 | основа для эпика 3 |
| Т5 | **Разрез `Integration.Web`** (516 с, 888 тестов) — единственный определяет wall-clock | аудит #11147, E2 | −3…4 мин |

#### 6.4 Локализация

**Как устроено сейчас (измерено).** Культуру выбирают **три собственных провайдера** `RequestCulture`: `PublicPathCultureProvider` (язык в пути), `UserSettingRequestCultureProvider` (claim пользователя) и cookie (`CultureEndpoints`, `CookieRequestCultureProvider`); `<html lang>` берётся из `CurrentUICulture` в `App.razor`. Тексты — пять ресурсов в двух языках: `AdminResource` (3 615 ключей), `PublicResource` (3 091), `SharedResource` (1 891), `StudioConditionsResource` (31), `ValidationMessages` (20). Основной объём — **не** сообщения валидации: ошибки домена переводит `DomainErrorLocalizer` по коду (`DomainErrorCodes`). Валидация DataAnnotations — малая поверхность: 21 файл с атрибутами, 13 `.razor` с `DataAnnotationsValidator`, 17 с `<EditForm>`; 11 файлов используют `ErrorMessageResourceType` через `ValidationMessages` (20 ключей). `AddValidation()` и `AddLocalization()` в `FlowOS.Web` не найдены прямым поиском по `Program.cs`; где регистрируется локализация — уточнить первой задачей (Л0).

**Что даёт .NET 11 (источник: Microsoft, «Validation in ASP.NET Core», «Blazor globalization and localization»).**

- `AddLocalization()` + `AddValidation()` включают локализацию сообщений валидации без пакета и без дополнительного переключателя; один и тот же механизм для Minimal API и Blazor `EditForm`. Ключи: `ErrorMessage` как ключ → `{Type}_{Member}_{Attribute}_Error` → `{Type}_{Attribute}_Error` → `{Attribute}_Error`; нет ключа — встроенное английское сообщение (**молча**: опечатка в ключе не даёт ошибки). Имя поля — `[Display(Name = "Ключ")]`. Общий ресурс — `ValidationOptions.LocalizerProvider = (_, f) => f.Create(typeof(ValidationMessages))`; нестандартный источник (БД, JSON) — свой `IStringLocalizerFactory`. Выбор культуры валидация не делает: она читает `CurrentUICulture`, который выставляют провайдеры запроса или цепочка Blazor.
- **Условия, при которых это не сработает** (все — из документа): метаданные генерирует source generator **в той сборке, где вызван `AddValidation()`** (модели в другой сборке — расширение `AddValidation` в каждой; это прямо касается переноса UI в RCL, §6.4 → Л5); корневую модель формы помечают `[ValidatableType]`; **модель, объявленная внутри `.razor`, генератор не видит** — а у нас такие есть (`FlowClientPicker.razor` объявляет класс с атрибутами внутри файла); без метаданных Blazor молча откатывается на валидацию только верхнего уровня без нового конвейера локализации; атрибуты с `ErrorMessageResourceType` **сами** ищут ресурс и новым локализатором не обрабатываются — то есть наши 11 файлов продолжат работать, но без ключевых соглашений.
- **Расхождение источников, которое надо разрешить до кода:** официальная статья (обновлена 2026-11-03) описывает `IValidationMessageFormatter` с методом `FormatMessage(CultureInfo, template, displayName)` для собственных атрибутов; статья в блоге владельца (материал №5) утверждает, что интерфейса в GA нет и надо переопределять `FormatMessage` у атрибута. Библиотечная страница подтверждает только `ValidationAttribute.FormatMessage(template, displayName)`. Проверка — компиляция небольшого примера на SDK 11.0.100 (он стоит на этом хосте).
- В Blazor Web App серверный prerender клиентской части по умолчанию сохраняет серверную культуру (`UseCultureFromServer`) — у нас нет WebAssembly-режима, так что на нас это не влияет; это **ещё один довод**, что в оболочке культуру придётся передавать самим.
- **Blazor Hybrid (MAUI)**: культура берётся с устройства; `IStringLocalizer` и `Microsoft.Extensions.Localization` работают; смена языка во время работы требует перезагрузки корня; **локализованные картинки из ресурсов Razor не отображает**; `IHtmlLocalizer`/`IViewLocalizer` не поддерживаются.

| № | Задача | Содержание и «готово» | Размер |
|---|---|---|---|
| Л0 | **Инвентаризация локализации** | Где регистрируются `AddLocalization`/`UseRequestLocalization`; какие провайдеры в каком порядке; какие 11 файлов с `ErrorMessageResourceType` и какие модели объявлены в `.razor`; список. Артефакт — раздел в `docs/architecture/ui-rcl-inventory.md` (1.1) | S |
| Л1 | **Эксперимент на одной форме** | Одна форма (например, `FlowClientPicker`): модель в `.cs`, `[ValidatableType]`, ключи по соглашению, `AddLocalization()` + `AddValidation()`. **Готово:** тест на обоих языках и тест «ключ не пропал» (для каждого ключа в `.resx` и `.uk.resx` есть пара), мутация — удалить ключ из `.uk.resx` → тест красный. Решение: переводить остальное или оставить `ErrorMessageResourceType` | M |
| Л2 | **Культура как зависимость** | `ICultureSource` (веб: три провайдера; оболочка: устройство + сохранённый выбор); `<html lang>` и cookie культуры уходят за него — часть 1.3 | M |
| Л3 | **Культура в оболочке** | перезагрузка корня при смене языка; ни одной локализованной картинки через ресурсы Razor (проверить `docs/ui`); формат дат/чисел — `CurrentCulture` устройства, сверить с `StudioTime` (часовой пояс студии) | M |
| Л4 | **`DisplayName<T>`** вместо ручных подписей — **отложено** до Л1: смысл только если формы переедут на `[Display]` | S |
| Л5 | **Регистрация валидации по сборкам** | после переноса UI в RCL: `AddValidationForUi()` в RCL и вызов из хоста и оболочки — иначе локализация сообщений тихо перестанет работать (документ называет это отдельно) | S |

**Л1 выполнена (22.12):** опыт на форме «создать человека» в `FlowClientPicker`, на net11 (SDK 11.0.100, `FlowOsTfm=net11.0`). Модель вынесена из `.razor` в `.cs`, помечена `[ValidatableType]`, у атрибутов нет `ErrorMessage`, `AddLocalization()` + `AddValidation()` с `LocalizerProvider` на `ValidationMessages`: набор из 12 тестов пикера зелёный на net11, поля отвечают по-украински и по-английски. **Ключ строится из имени класса атрибута целиком, с суффиксом:** `{Тип}_{Поле}_{Атрибут}Attribute_Error`, то есть `ClientPickerCreateModel_FirstName_RequiredAttribute_Error`; в тексте документации суффикса нет, и ключи без него молча давали английский текст по умолчанию (это видно в сгенерированном `ValidatableInfoResolver.g.cs`, `FindLocalizedTemplate`: порядок `ErrorMessage` как ключ → тип+поле → тип → только атрибут). Метаданные генерируются, если `AddValidation()` вызван в сборке с моделями (`FlowOS.Web.UI`), перехватчик включается для любого TFM ≥ 10 (`InterceptorsPreviewNamespaces`), в `Microsoft.NET.Sdk.Razor` тоже. **На net10 это нельзя везти в прод:** `ValidationOptions.LocalizerProvider` есть только в net11, а атрибут `[ValidatableType]` на net10 даёт `ASP0029` (только для оценки) и спорит по имени со встроенной копией генератора (`CS0104`); без локализатора украинский текст на проде пропал бы. **Решение:** оставить `ErrorMessageResourceType` во всех 11 файлах и не переводить остальное, пока прод на net10 (до В7); после В7 перевод остаётся небольшой задачей по 20 ключам `ValidationMessages` (не механической: у каждого файла свои ключи). В код пошли только тесты: пары ключей `.resx` / `.uk.resx` (все ключи, в обе стороны) и ответ формы на обоих языках; мутация — убрать `FirstNameRequired` из `.uk.resx` — делает красными три теста из четырёх (оба теста пар и ответ формы на uk), английский остаётся зелёным.

#### 6.6 База данных: EF Core 11, Npgsql 11, PostgreSQL

Источники: Microsoft «What's new in EF Core 11» (обновлена 2026-08), «Breaking changes in EF Core 11» (обновлена 2026-11-23), заметки Npgsql 11.0 и провайдера Npgsql EF Core 11.0. Для нас неприменимо и **не разбиралось**: Cosmos DB, SQL Server (векторный поиск, full-text, JSON-индексы SQL Server, temporal), SQLite — в базе проекта нет ни одной из этих СУБД.

**Исходные данные (измерено).** PostgreSQL 16 везде: `compose.yaml`, tests (`SharedPostgresContainer`), staging, demo и **prod** в `flowos-ops` (`postgres:16-alpine`). 23 `DbContext`, ≈440 миграций в 21 папке (Platform 105, Scheduling 55, Payments 38, Practitioner 38, Relationships 28 …), `dotnet-ef 10.0.8` закреплён в `.config/dotnet-tools.json` с `rollForward: false`. `Program.cs` на старте применяет миграции для 19 контекстов (в области строк 1695–1740, дальше не читал); не попали в эту область `ComplianceDbContext`, `ConversationsDbContext`, `LeasingDbContext`, `OutboxDbContext` — где они мигрируются, не проверено. Пакеты: `Npgsql 10.0.3`, `Npgsql.EntityFrameworkCore.PostgreSQL 10.0.2`, EF Core 10.0.8. Уникальный механизм: блокировки `pg_advisory_xact_lock` через `ExecuteSqlInterpolatedAsync` (`HallWindowLock`, блокировки ёмкости в `BookingRepository`, `PaymentsDbContext`), `LISTEN/NOTIFY` в `OutboxNotifyListener`, расширение `btree_gist` (Scheduling).

**Что меняется и затрагивает нас**

| № | Изменение | Что у нас | Действие | Источник |
|---|---|---|---|---|
| Д1 | Npgsql 11: ключ `Multiplexing` удалён | `OutboxNotifyListener.cs:79` задаёт `Multiplexing = false` — единственная **compile-ошибка** net11 (аудит #11147); `Multiplexing` в строках подключения (`compose`, `appsettings*`, секреты) не искали | удалить строку и ключ в конфигурации всех стендов; проверить `secrets/` без чтения значений | Npgsql 11 |
| Д2 | Npgsql 11: метка метрики пула `db.client.connection.pool.name` берётся из `Application Name`, если у data source нет имени | четыре контекста задают `SetApplicationName("FlowOS")`, листенер — `flowos-outbox-listener`; метка сменится на **prod-дашбордах и алертах** (`grafana.flowos.in.ua`) — запросов с этой меткой в репозиториях `FlowOS`/`flowos-ops` не нашёл (json/yaml/md/cs), но дашборды Grafana могут жить вне репозиториев | задать `NpgsqlDataSourceBuilder.Name` явно; проверить дашборды в Grafana; прод — только чтение | Npgsql 11 |
| Д3 | Npgsql 11: пакет `Npgsql.DependencyInjection` влит в `Npgsql`; удалены устаревшие перегрузки; `NpgsqlLargeObjectManager` удалён | отдельного пакета в `Directory.Packages.props` нет; large objects не нашёл | проверка компиляцией (аудит: собралось) | Npgsql 11 |
| Д4 | Провайдер EF: целевая версия PostgreSQL по умолчанию 16 (было 14) | везде PG16 — совпадает; `SetPostgresVersion` не нужен | зафиксировать в тесте, что стенды не ниже 16 | Npgsql EF 11 |
| Д5 | Провайдер EF: **serialization failure (`40001`) и deadlock (`40P01`) в `SaveChanges` теперь бросают `DbUpdateConcurrencyException`** (PostgresException — внутри) | 30 файлов ловят `DbUpdateConcurrencyException` (Telegram, Relationships, Payments, Messenger, Memberships, CRM, `TrySaveConcurrentlyAsync` в 53 местах). Изоляция `Serializable` не используется (`IsolationLevel` не найден), но взаимные блокировки возможны там, где несколько advisory-lock и обновлений | **гипотеза, не измерена:** обработчики, трактующие это исключение как «проиграл гонку, пропустить/повторить», начнут так же трактовать дедлок; пройтись по 30 файлам, решить, где дедлок должен падать громко; добавить тест на реальной БД | Npgsql EF 11 |
| Д6 | EF 11: **`MigrationsNotFound` по умолчанию бросает исключение** (раньше — запись в журнал) | аудит #11147 уже нашёл 2 падения для `BuildingBlocks.Infrastructure`; в старте — `MigrateAsync` по 19 контекстам; `OutboxDbContext` вероятно без миграций | для контекстов без миграций — убрать `MigrateAsync` или `ConfigureWarnings(Ignore(MigrationsNotFound))` осознанно; задача #11153 | EF 11 |
| Д7 | EF 11: **имена классов новых миграций включают ID миграции**; **снимок модели записывает ID последней миграции** (сознательный конфликт слияния при расходящихся ветках) | ≈440 миграций, 21 папка; пары агентов открывают миграции параллельно; конфликт в `*ModelSnapshot.cs` станет **обычным**, а не редким — до этого разошедшиеся ветки сливались молча | описать в `docs/process`, как разрешать (оставить одну ветку миграций, пересоздать вторую); добавить в чек-лист агента; имена старых миграций не меняются | EF 11 |
| Д8 | EF 11: split-запросы **бросают `DbQueryConcurrencyException`** при конкурентном изменении (раньше молча давали пустую коллекцию) | один `AsSplitQuery` (`ActOccurrenceRepository`) | обработать исключение или убрать split; тест | EF 11 |
| Д9 | EF 11: **JSON-коллекции owned-типов без явного ключа устарели**; `Property()` больше не делает примитивную коллекцию (нужен `PrimitiveCollection`) | 7 вызовов `ToJson()`, 39 строк `ComplexProperty`/`ComplexCollection`, одна `OwnsMany…ToJson` | пройти семь мест; для коллекций задать ключ; сверить сгенерированный снимок на пустую разницу | EF 11 |
| Д10 | `dotnet-ef` 11: `EF tools` больше не тянут `Microsoft.EntityFrameworkCore.Design`; MSBuild-свойство `EFOptimizeContext` удалено | инструмент закреплён 10.0.8 с `rollForward: false`; `Design` в пакетах есть | поднять инструмент вместе с пакетами; проверить `migrations add` на одном контексте до массовой замены (аудит этого не делал) | EF 11 |
| Д11 | Провайдер EF: откат только что созданной начальной миграции теперь удаляет enum/range/collation | наших enum на уровне БД не нашёл (`HasPostgresEnum`/`HasPostgresRange` — 0); `HasPostgresExtension("btree_gist")` — есть | не затрагивает; фиксируем как проверенное | Npgsql EF 11 |
| Д12 | `ExecuteSqlInterpolatedAsync`/`FromSqlInterpolated` — предупреждение `CS0618` (аудит: 24 вызова) | 8 файлов вне миграций, **включая блокировки `pg_advisory_xact_lock`** (`HallWindowLock`, `BookingRepository:371`) — часть защиты ёмкости и окон | заменять на `ExecuteSqlAsync` **только вместе с тестом на настоящем Postgres** (два параллельных запроса — второй ждёт): ошибка здесь не падает в тестах с InMemory, а ломает гонку записи | аудит #11147 |

**Что .NET 11 и провайдеры дают базе (возможности)**

| № | Возможность | Выигрыш для нас | Решение |
|---|---|---|---|
| Е1 | **Лучший SQL для to-one join в split-запросах** (−29 % в замере Microsoft) и **без лишних ключей в `ORDER BY`** (−22 %) | почти не пригодится: у нас один `AsSplitQuery`; одиночные запросы с `Include` ссылочных навигаций получают второй выигрыш бесплатно | замер на staging, не отдельная задача |
| Е2 | **Удаление лишних `CAST` в SQL** (value-конвертеры) | у нас десятки строго типизированных идентификаторов с конвертерами (`ClientId`, `SlotId` …): лишний `CAST` мог закрывать индекс | **гипотеза**: проверить `EXPLAIN` для трёх самых горячих запросов до и после (расписание, записи, оплаты) |
| Е3 | **JSON-индексы и `EF.Functions.JsonContains/JsonExists` для `ToJson()`** (Npgsql EF 11); `JsonPathExists` — только PostgreSQL 17+ | JSON у нас 7 мест — выгода малая; `JsonPathExists` недоступен на PG16 | не делать, пока JSON не станет частью горячих запросов |
| Е4 | **Сложные типы: ключи и индексы по вложенным свойствам, TPT/TPC с JSON** | 39 использований `ComplexProperty` — в основном объекты-значения; индексы по вложенным полям уберут «плоские» дубли колонок | кандидат при следующем касании модели; не в этом мейлстоуне |
| Е5 | **`dotnet ef database update --add`, `.config/dotnet-ef.json`, `--context "*"`, `migrations remove --offline`** | `--context "*"` — одна команда на 23 контекста вместо цикла; `.config/dotnet-ef.json` убирает `--project/--startup-project` из подсказок агентам; `--add` — для контейнера без пересборки (нам пока не нужно) | включить `dotnet-ef.json` и `--context "*"` в `flowos-tooling` и `dev.ps1` |
| Е6 | **Индексы с `IsCreatedConcurrently()` удаляются concurrently**, расширения ставятся с `CASCADE`, `UseNoIdentityGeneration`, `UseDatabaseEncoding` | `IsCreatedConcurrently` не нашёл; миграции на prod — только по политике (`pg_dump` до) | не затрагивает |
| Е7 | **`FullJoin`/`LeftJoin`/`RightJoin`, `MaxBy`/`MinBy`, `GroupBy` с навигациями** | чистый запросный сахар; ни один сценарий не ждёт | не планировать |
| Е8 | **Temporal-ограничения PostgreSQL 18 (`WithoutOverlaps`, `WithPeriod`)** | сегодня пересечения занятий/залов держит `btree_gist` и `HallWindowLock`; PG18-ограничения могли бы заменить блокировку | **не сейчас**: PG16 → 18 — отдельное решение владельца и политика prod; описать как кандидат на будущее |
| Е9 | **Smaller SDK-образ, MSBuild-сервер, воспроизводимый digest** — к базе не относятся | см. 6.5 | — |

**Задачи (в эпике 2, слой «база»)**

| № | Задача | «Готово» | Размер | Зависит |
|---|---|---|---|---|
| Д-0 | Инвентаризация DB-риска: какие 4 контекста где мигрируются; все ключи `Multiplexing`/`Application Name` в конфигурации и секретах стендов (без чтения значений); дашборды Grafana с `pool.name` | таблица в `docs/architecture/` с «найдено / не найдено» по каждому пункту Д1–Д12 | S | — |
| Д-1 | Пакеты и инструмент: `Npgsql`, `Npgsql.EntityFrameworkCore.PostgreSQL`, `Microsoft.EntityFrameworkCore*` → 11.x; `dotnet-ef` → 11.x | сборка зелёная; `dotnet ef migrations list --context "*"` печатает все контексты | S | #11150 |
| Д-2 | Д1, Д3, Д4: правка строки подключения и `OutboxNotifyListener`, имя data source | тест «имя пула задано»; ни одного `Multiplexing` в репозиториях | S | Д-0 |
| Д-3 | Д6 + #11153: миграции и `MigrationsNotFound` | старт на чистой БД и на копии staging применяет все миграции; для контекстов без миграций решение записано | M | Д-1 |
| Д-4 | **Д12: блокировки** — замена `ExecuteSqlInterpolatedAsync` с тестом на реальном Postgres (`RequiresContainer`) на параллельность `pg_advisory_xact_lock` | тест: две параллельные транзакции на один ключ — вторая ждёт; красный до замены не нужен, красный на мутации (убрать блокировку) | M | Д-1 |
| Д-5 | **Д5: дедлоки и сериализация** — просмотр 30 файлов, отметка «лови/падай», тест на реальной БД с искусственным дедлоком | список решений в PR; хотя бы один тест на дедлок в `SaveChanges` | M | Д-1 |
| Д-6 | Д7: процесс миграций — абзац в `docs/process`, чек-лист агентов, `.config/dotnet-ef.json` | пример разрешения конфликта снимка | S | Д-1 |
| Д-7 | Д8, Д9: split-запрос и семь `ToJson()` | пустая разница снимка после обновления; тест на исключение split | S | Д-1 |
| Д-8 | Е2: замер `EXPLAIN` трёх горячих запросов до/после | цифры в комментарии к issue; решение «ничего не делать» — допустимо | S | Д-1 |
| Д-9 | Миграция на prod — **только по политике**: `pg_dump` до, продвижение по digest, окно релиза; прод остаётся на PG16 и net10 до решения В7 | не часть мейлстоуна; записано как условие | — | В7 |

**Д-0 выполнена (19.12):** итог по Д1–Д12 — [`docs/architecture/net11-db-risk-inventory.md`](../architecture/net11-db-risk-inventory.md).

**Д-1 выполнена (21.12):** версии пакетов, которые идут вместе с рантаймом, следуют за `FlowOsTfm` (`Directory.Packages.props`): по умолчанию остаются 10.0.16 / Npgsql 10.0.4 / Roslyn 5.0.0, под `-p:FlowOsTfm=net11.0` — 11.0.1 / 11.0.0 / 5.9.0 (EF Core 11 требует Roslyn 5.9). `FlowOS.Web` на net11.0 восстанавливается и собирается: 0 ошибок (измерено 21.12 на SDK 11.0.100; проходит и сборка по умолчанию на net10.0). `dotnet-ef` 11.0.1 запущен против этих пакетов: `migrations list` печатает миграции. Условие `--context "*"`: он ищет контексты **в одной сборке** и только через `IDesignTimeDbContextFactory`, поэтому запускать его надо по проекту каждого модуля (`--project src/Modules/<M>/FlowOS.Modules.<M>.Infrastructure`, **без** `--startup-project`: с ним звёздочка отвечает `No DbContext named '*'`), а не одной командой из `FlowOS.Web`. Манифест `.config/dotnet-tools.json` остаётся на dotnet-ef 10.0.16 до перехода на net11 (в нём нет условий); на время канарейки 11.0.1 ставят в отдельный каталог (`dotnet tool install dotnet-ef --version 11.0.1 --tool-path <dir>`) и запускают с `FlowOsTfm=net11.0`, после `dotnet restore` с тем же значением.

**Д-3, замер на чистой базе (21.12):** `FlowOS.Web`, собранный на net11.0 (SDK 11.0.100, пакеты 11.x из Д-1), запущен в `Development` против пустого PostgreSQL 16 (две базы: `Platform`, `Integrations`). Старт применил миграции сам: `/health/migrations` ответил `Healthy`, «all 24 context(s) are current», `pending` пуст, `__EFMigrationsHistory` базы `Platform` — 444 строки; в журнале ни `MigrationsNotFound`, ни ошибок. Второй старт на той же базе ничего не добавил (444 строки, те же 24 контекста). Контекст без миграций один — `OutboxDbContext`: его таблицы создают миграции других контекстов, он сам не мигрируется (решение записано в [`net11-db-risk-inventory.md`](../architecture/net11-db-risk-inventory.md), Д6). **Старт на копии staging (23.12, по гранту `ssh:staging`, выданному владельцем):** снят `pg_dump -Fc` базы `flowos` контейнера staging (412 МБ в базе, 47 МБ дамп), восстановлен в одноразовый локальный PostgreSQL 16 (ошибки восстановления — только пять `GRANT` на роль `flowos_analytics_ro`, которой локально нет). `FlowOS.Web` на net11.0 (SDK 11.0.100) запущен в `Development` с теми же двумя строками подключения, что у staging (обе на одну базу `flowos`, роль `flowos`): `/health/live` и `/health/ready` — 200, `/health/migrations` — `Healthy`, «all 24 context(s) are current», `pending` пуст, `MigrationsNotFound` и ошибок миграций в журнале нет, строк в таблицах истории не прибавилось (staging уже на текущей схеме). Контроль — тот же запуск на net10: тот же ответ. **Ловушка при воспроизведении:** подключение под ролью `postgres` вместо `flowos` падает на `42P07 relation "content_pages" already exists` и на net10 тоже — `search_path` роли `flowos` начинается со схемы `flowos`, где лежит общая таблица истории; под другой ролью EF ищет её в `public` и считает миграции неприменёнными. Копия и дамп удалены после замера; на staging ничего не писалось.

**Д-6 выполнена (21.12):** процесс миграций описан в [`docs/process/ef-migrations.md`](../process/ef-migrations.md): добавление, что меняет EF 11 (имя класса с ID, снимок хранит ID последней миграции), порядок разрешения конфликта снимка с разобранным примером, чек-лист агента. `.config/dotnet-ef.json` добавлен с одним ключом `noColor`; `dotnet-ef` 11.0.1 читает файл, ищет его вверх от текущей папки, пути в нём считаются от папки с `.config` (измерено 21.12). `project`, `startupProject` и `context` в файл не заложены — на 21 проект общего значения нет. Описание поведения EF 11 про ID миграции взято из заметок к релизу и на этом репозитории ещё не измерено; в документе это сказано.


**Д-8 выполнена (22.12): ничего не делать.** Проверено на настоящей PostgreSQL 16 с миграциями всех трёх модулей, один и тот же пробный тест на net10 (EF 10.0.16) и на net11 (EF 11.0.1). Три запроса: окно слотов (`ScheduleSlotRepository.GetInWindowAsync`), записи по набору слотов (`BookingRepository.GetBySlotIdsAsync`), окно оплат с join заказов (`PaymentRepository.GetByTenantInWindowAsync`). Текст SQL на net10 и net11 **совпадает до символа** во всех трёх (меньше колонок, параметров и `CAST` нет ни там, ни там: `s.tenant_id = @tenantId`, `b.slot_id = ANY (@ids)`, `o.payee_id = @tenantId_Value`), схема та же (38 `CREATE INDEX`, 15 `CREATE TABLE` в обоих прогонах). Отличается только служебная работа EF 11 с `__EFMigrationsHistory` при миграции (блок `DO … BEGIN … EXCEPTION`, вместо `LOCK TABLE`). Раз текст запроса и индексы те же, `EXPLAIN` на этих данных не может отличаться, поэтому цифры планов не снимались: гипотеза Е2 про лишние `CAST` на value-конвертерах не подтверждена для этих трёх запросов. Предел: проверены три запроса, выбранные как самые частые окна расписания, записей и оплат, а не все с `ClientId`/`SlotId` в фильтре; таблицы пусты, поэтому сравнивался текст, а не время.
**Д-7, замер (21.12), Д9 выполнена, Д8 — нет:** *Д9.* В коде **два** явных `ToJson` у `OwnsMany` (оба в `PlatformDbContext`: шаги запроса на персональные данные и «было → стало» в записи аудита оператора), а не семь; `ComplexCollection` нет вовсе, `ComplexProperty` — в восьми модулях (Platform, Attendance, Booking, ContentHub в двух контекстах, LearningPaths, Leasing, Payments, Scheduling). Эти модули собраны на net11.0 (SDK 11.0.100, пакеты 11.x), и `dotnet-ef` 11.0.1 `migrations has-pending-model-changes` по каждому контексту ответил «No changes have been made to the model since the last migration»; сборка восьми модулей — 0 предупреждений, 0 ошибок (Web — 1 предупреждение, как и в Д-3). У ContentHub нет design-time фабрики, поэтому проверка шла через `FlowOS.Web` как стартовый проект; `--context "*"` эта команда не принимает. Явный ключ коллекции задавать не пришлось: предупреждения об устаревании нет, разница снимка пуста. Не проверено: остальные модули (в них нет ни `ToJson`, ни `ComplexProperty`) и запуск миграций на копии данных. *Д8.* Один `AsSplitQuery` — `ActOccurrenceRepository.Aggregates`. В EF 11.0.1 (`Microsoft.EntityFrameworkCore.Relational`) есть `Microsoft.EntityFrameworkCore.DbQueryConcurrencyException : Exception` — родителя и дочерние строки split-запроса нельзя сопоставить, потому что данные изменились во время запроса; документация рекомендует поймать её и выполнить запрос заново, лучше в snapshot/serializable-транзакции. В EF 10 типа нет, поэтому на сборке net10 его нельзя ни поймать по типу, ни вызвать в тесте: поэтому код обработки и тест собираются только под net11 (`#if NET11_0_OR_GREATER`). **Сделано (24.12, #11863):** все загрузки агрегата в `ActOccurrenceRepository` идут через один повтор — до трёх попыток, перед повтором отсоединяется то, что неудачная попытка успела взять в трекер. Тест `ASplitReadOvertakenByAWrite_IsReadAgain` перехватчиком команд открывает вторую occurrence между запросом родителей и запросом дочерних строк: без повтора — `DbQueryConcurrencyException`, без отсоединения — возвращается старая копия первой. Измерено на SDK 11.0.100 с `-p:FlowOsTfm=net11.0`.

**Д-5 выполнена (21.12):** замер на реальной PostgreSQL 16 с двумя транзакциями, берущими две строки в разном порядке (40P01), и двумя `Serializable` (40001). На net10 (EF 10.0.16, Npgsql 10.0.4) проигравший получает `InvalidOperationException` («likely due to a transient failure») → `DbUpdateException` → `PostgresException`: ни один `catch (DbUpdateConcurrencyException)` его не ловит, ошибка идёт наружу. На net11 (EF 11.0.1, Npgsql 11.0.0) тот же проигравший получает `DbUpdateConcurrencyException` → `PostgresException`, то есть после перехода каждый такой `catch` принял бы дедлок за «другой писатель победил». `IsolationLevel` в коде не используется, так что 40001 появится только если его добавят. Просмотрены все 37 файлов с `DbUpdateConcurrencyException`. **Ловить (оставлено как есть):** где перехват превращается в доменный конфликт или `return false`, а вызывающий перечитывает и повторяет то же самое: Shop, Gamification, LearningPaths, ActOccurrence, Membership, PhoneVerificationCode, Subscription, SubjectHidingStore, SignInProviderVerificationStore, контакт-запрос (Relationships), HallSeekRequest, MembershipGift, TeacherMembership (оба перехвата, свипер повторит), Payment и PaymentProviderConnection (вебхук перечитывает и применяет тот же переход), Collaboration/ContactRequest/SessionInterest/TeacherSeek, DataExportPackage, ApiAccess, AlarmSignal, четыре link-code репозитория (false = «уже погашен», безопасно повторить). **Падать (добавлен `when (!ex.IsDatabaseAbort())`):** где перехват сообщает пользователю конкретный факт — `InstructorInvitationClient` («уже принято»), `HallSeekOfferClient` (два перехвата, «больше не предлагается»), `TeacherGiftSaleDetail` и `TeacherGiftReturnSheet` («закрыто кем-то другим»), `FeedbackSubmissionRepository` (`feedback.invalid_transition`). `IsDatabaseAbort` обходит всю цепочку исключений, потому что обёртка на net10 и net11 разная. Тест `DatabaseAbortTests` делает настоящий дедлок и проверяет, что проигравший распознан, а обычная проигранная гонка по токену конкурентности — нет; без условия внутри хелпера дедлок-тест краснеет. Единая точка (`SaveChangesInterceptor`) проверена и отвергнута: на net11 `SaveChangesFailed` не срабатывает для этих ошибок (замер: перехватчик зарегистрирован, `SavingChangesAsync` вызывался 7 раз, `SaveChangesFailed` — ни разу).

**Что для базы следует из мейлстоуна целиком.** Оболочка (эпик 3) **не касается БД** — приложение на телефоне не подключается к PostgreSQL; её данные идут через API первой стороны (3.2), и все решения выше относятся только к серверу. Этот раздел не требует решения владельца, кроме В7 (прод остаётся на net10) и Д-9.

#### 6.5 Остальное

- **Образ и сборка** (из аудита #11147): I1 — публикация `-r linux-x64` (−115 МБ), контрольные суммы и пин базовых образов, воспроизводимый digest (`SOURCE_DATE_EPOCH`), MSBuild-сервер. Не дублируем — ссылка на аудит.
- **Зависимости**: `Radzen.Blazor` 10.4.7 → 13.x, `OpenIddict` 7.5 → 7.9, пакеты Microsoft 10.0.8 → 11.0.x; каждая смена — отдельный PR с замером.

**Риски эпика 2** (§8: Р3–Р7). ≈390 предупреждений становятся ошибками Release (аудит) — закрепить `AnalysisLevel` на время; EF 11 и миграции: `Integration.Migrations` обязателен, а миграция для prod — с `pg_dump` до деплоя; сторонние пакеты без net11-релиза; аппаратная база (П2); passkeys (#11153) не катить без бэкапа.

### Эпик 3 — Оболочка Blazor Hybrid (MAUI + BlazorWebView)

**Цель.** Приложение `FlowOS.App` (MAUI, net11, CoreCLR) показывает UI из `FlowOS.Web.UI` в `BlazorWebView`; данные идут через HTTP-реализации интерфейсов эпика 1 поверх API первой стороны; вход, push, deep links и офлайн-снимок работают на устройстве. Первый срез — **сценарии студента**: вход, расписание, запись и отмена, «Мои оплаты», уведомления.

**Вне эпика:** сценарии администратора студии и платформы (остаются в вебе), магазин приложений (В5), Windows/macOS (В4).

**Критерии приёмки.** Сборка Android и iOS из одного RCL; сквозной сценарий «вошла → увидела расписание → записалась → отменила» проходит на реальном устройстве каждой платформы; холодный старт и размер пакета измерены и записаны против порога, который назначит владелец; токены лежат только в защищённом хранилище.

| № | Задача | Содержание и «готово» | Размер | Зависит |
|---|---|---|---|---|
| 3.0 | **Решения В1–В6** | Ответы владельца записаны в `decisions-…`; правка `stack.md` и `AGENTS.md` по `core-edit:ok` | — | владелец |
| 3.1 | **ADR-0032: аутентификация и транспорт первой стороны** | Публичный клиент, code + PKCE (S256), refresh-токены с ротацией и отзывом семейства (как в ADR-0028, но для первой стороны), защищённое хранилище, привязка к устройству, что делает отзыв при смене пароля. **Требования Microsoft к Hybrid (источник, «Blazor Hybrid authentication and authorization»):** вход выполняется нативно через системный браузер (`WebAuthenticator`), **не** внутри `BlazorWebView` и не JS-библиотекой OAuth; токен не передаётся в JS — HTTP-вызовы делает .NET-код, а если вызов из JS неизбежен, запрос перехватывается и временный токен подменяется настоящим после проверки адреса назначения. В Blazor интегрируется только пользователь: свой `AuthenticationStateProvider` (`NotifyAuthenticationStateChanged` при входе и выходе). Следствие: наши `SignInPage`, `ForgotPasswordPage`, `VerifyEmailPage`, `InvitePage` и `TelegramSignInWaitingPage` (все с `HttpContext`) в оболочке **не используются** — их роль играет страница согласия в системном браузере. Какие эндпоинты API первой стороны нужны первому срезу | M | 3.0 |
| 3.2 | **API первой стороны (срез студента)** | Эндпоинты в `FlowOS.Web` (или отдельный проект API) по списку из 3.1; OpenAPI 3.2; ограничения скорости; **тесты авторизации по каждому эндпоинту** (чужой tenant не читается — `ITenantOwned` остаётся жёстким инвариантом) | L | 3.1, 1.5 |
| 3.3 | **HTTP-реализации `I*Client` (срез студента)** | Сборка `FlowOS.Client.Http`: по реализации на интерфейс из Contracts; общий обработчик (токен, ретраи, ошибки в доменные коды `DomainErrorCodes`); контрактные тесты: один и тот же набор проверок на серверной и HTTP-реализации | L (серия) | 1.9, 3.2 |
| 3.4 | **Проект MAUI и `BlazorWebView`** | `src/App/FlowOS.App`, `index.html`, `AdditionalAssemblies` RCL, DI оболочки, `ExternalAuthStateProvider` по гайду Hybrid, `TryDispatchAsync` для нативной навигации; Android API ≥ 24 | L | 1.6, 2 (канарейка зелёная) |
| 3.5 | **Реализации платформенных интерфейсов** | `IClientStorage` → `SecureStorage`/`Preferences`, `IExternalNavigator` → deep links и системный браузер, `IShareService`, `IThemePreference` по системной теме, `IRequestContext` без HTTP | M | 1.3, 3.4 |
| 3.6 | **Вход** | `WebAuthenticator` + PKCE (3.1): системный браузер открывает вход FlowOS (телефон, passkeys, Telegram — как на вебе, без изменений), возвращает код по зарегистрированной схеме URL; `ExternalAuthStateProvider` отдаёт пользователя компонентам. Passkeys идут через системный браузер, а не `BlazorWebView` — **гипотеза**, проверить на устройстве обеих платформ. Выход и отзыв токена — тоже здесь | L | 3.1, 3.4 |
| 3.7 | **Push** | Сегодня Web Push (`WebPush` 1.0.13) и PWA; оболочке нужны FCM и APNs. Абстракция `IPushRegistration` из 1.3; серверная часть — в модуле `Notifications`; согласие по правилам продукта | L | 1.3, 3.2 |
| 3.8 | **Офлайн-снимок** | ADR-0031 (IndexedDB, узкая read-модель, по умолчанию выключен) — в Hybrid `BlazorWebView` использует локальное хранилище веб-вью; проверить, переживает ли оно обновление приложения и очистку | M | 3.4 |
| 3.9 | **Тесты** | Component (bUnit) на RCL остаются; контрактные тесты 3.3; `dotnet test` на устройстве для Android и iOS (шаблоны `androidtest`/`iostest`) в расписании (В6); E2E-сценарий студента | L | Т4, 3.4 |
| 3.10 | **CI и сборка** | Workflow по расписанию и по тегу, не в PR-гейте; workload `maui`; артефакты APK/AAB, IPA; размер и холодный старт — в отчёт | M | В6 |
| 3.11 | **Релиз и флаги** | Незавершённое поведение — за выключенным по умолчанию флагом релиза (`docs/process/feature-flags.md`); как оболочка уживается с недельным окном promotion (`release-windows.md`) | S | 3.4 |
| 3.12 | **Справка и политики** | Статья в `docs/help/articles`; политика конфиденциальности/данных для магазинов — владелец | S | 3.10 |

**Риски эпика 3** (§8: Р8–Р11). **HTTP-реализации всех 172 интерфейсов сразу не нужны**: срез студента охватывает их часть, какую — неизвестно до задачи 1.1; это главный источник ошибки в оценке. Стили в веб-вью зависят от платформы (источник) — проверка 390 px на обеих. В оболочке нет заголовков CSP из веба (`App.razor` остаётся в хосте); при этом часть кода менялась ради CSP — проверить, что ничего не зависит от заголовка. Radzen в `BlazorWebView` (57 файлов) — измерить на срезе. MAUI CoreCLR молод: отладчик и Hot Reload ограничены, Android по размеру и старту в пределах 10 % от Mono (источник). Раздел «Blazor Hybrid» релиз-нот ASP.NET Core 11 пуст.

## 7. Порядок и критический путь

```text
Эпик 2:  #11150 → #11151/#11152/#11153 → канарейка (#11160) ──┐
                                                               ├→ 3.4 MAUI + BlazorWebView
Эпик 1:  1.1 → 1.2 → 1.3/1.4/1.5 → 1.6 → 1.7 (серия) → 1.9 ──┘
                                              ↘ 3.1 (ADR) → 3.2 (API) → 3.3 (клиенты) ─→ 3.5…3.9
```

Критический путь — Эпик 1 → 3.4; на него влияет Эпик 2 только через зелёную канарейку. Параллельно можно вести П1–П3 (эпик 2) и 3.1 (ADR). **Первый видимый результат** — зелёная канарейка net11; **второй** — RCL, собирающийся из двух хостов; **третий** — первая студенческая страница на телефоне.

## 8. Реестр рисков мейлстоуна

| № | Риск | Вероятность | Влияние | Митигация |
|---|---|---|---|---|
| Р1 | Радиус переноса UI (≈533 файла) и параллельные правки | высокая | конфликты, красный `main` | перенос по областям, один PR — одна область, нулевое поведение |
| Р2 | `board-gate` и другие хуки привязаны к пути `src/Web/**` | высокая | блок PR | задача в flowos-ops до 1.7 |
| Р3 | ≈390 предупреждений net11 → ошибки Release | подтверждена аудитом | красный CI | закрепить `AnalysisLevel`, чинить пачками |
| Р4 | EF 11 / passkeys / миграции | подтверждена | схема prod | бэкап `pg_dump`, миграция + тест на реальной БД |
| Р5 | Стороннее без net11 (OpenIddict 8 — preview, WebPush, Telegram.Bot, SkiaSharp в MAUI) | средняя | блокер | канарейка, остаться на текущих мажорах |
| Р12 | База: дедлоки теперь приходят как `DbUpdateConcurrencyException` (Д5) и ломают смысл «проиграл гонку»; замена `ExecuteSqlInterpolatedAsync` ломает advisory-блокировки (Д12); метка метрики пула меняется на prod (Д2); конфликты снимка моделей станут обычными (Д7) | средняя | гонки записи, слепые дашборды | §6.6: тесты на настоящем Postgres, процесс миграций |
| Р6 | Аппаратная база net11 строже | неизвестна | процесс не запустится | П2 до деплоя |
| Р7 | net11 — STS, поддержка кончается в тот же день, что у net10 LTS (по аудиту, перепроверить) | факт | мейлстоун не даёт запаса | В7 |
| Р8 | Объём HTTP-реализаций `I*Client` | высокая | сроки | задача 1.1 даёт число; срез по сценариям |
| Р9 | Аутентификация в оболочке — необратимый протокол; вход обязан идти через системный браузер, не через `BlazorWebView` | — | безопасность | ADR до кода (3.1), владелец ратифицирует |
| Р10 | Магазины, юрлицо, деньги на macOS-раннеры | — | сроки вне агента | В4–В6 |
| Р11 | Нарушение тенантной изоляции в новом API | — | утечка данных | тест авторизации на каждый эндпоинт, `ITenantOwned` без исключений |

## 9. Как это разложить в GitHub (после одобрения)

- **Мейлстоун:** «M11 — .NET 11 и нативная оболочка (Blazor Hybrid)». Срок не назначаю (нужен ответ В4–В6). Текущие мейлстоуны M0–M10 живут по `flowos milestone list --state all`.
- **Три эпика** с критериями приёмки из §6; **задачи** — по таблицам, каждая — одной issue со стеком PR по слоям; не по issue на слой.
- Каждой задаче: `Trace IDs`, `Design sources reviewed` (для UI — доска из `board-index.md`, для домена — диаграмма модуля), `Definition of done` из таблицы.
- Существующие #11150–#11153, #11160, #11377 — перепривязать, не пересоздавать. Метки найденного по процессу — `self-improve` + `cli-gap`/`instruction-gap`/`tool-bug`.

## 10. Что не измерено и что не прочитано

- **Не измерено**: сколько из 172 `I*Client` нужно срезу студента; стоимость HTTP-реализаций; влияние Runtime Async на наш стек; старт и размер оболочки; работа Radzen и `OpenIddict` в `BlazorWebView`; аппаратные базы хостов (П2). Запускать net11-сборку этого репозитория в этой сессии я не стал (`global.json` закрепляет 10.0.300; прогон уже сделан в аудите #11147 на копии).
- **Дочитано 2026-11-27**: страница безопасности Blazor Hybrid (раздел про токены и системный браузер учтён в 3.1 и 3.6; примеры `AuthenticationStateProvider` для WPF/WinForms не нужны), хвост Libraries, хвост релиз-нот ASP.NET Core 11, статьи «Validation in ASP.NET Core» и «Blazor globalization and localization» (§3, §6.4).
- **Не прочитано**: ни одного материала из списка владельца целиком не осталось непрочитанным; но статьи **MAUI-блога** — только те, что в списке; сведения о GA и Preview в них датированы июлем 2026 (вторая) и могут устареть — перед эпиком 3 свериться.
- **База (§6.6)**: не читал Cosmos/SQL Server/SQLite-части документов EF 11 (в проекте их нет); не проверено, где мигрируются `ComplianceDbContext`, `ConversationsDbContext`, `LeasingDbContext`, `OutboxDbContext`; дашборды Grafana на `pool.name` не просматривал (ни в одном из двух репозиториев запросов не нашёл); `ExplainAnalyze` и поведение дедлока на Npgsql EF 11 не измерялись.
- **Не проверено компиляцией**: наличие `IValidationMessageFormatter` в GA-пакете (расхождение источников, §6.4).
- **Допущение**: сведения о Preview/GA .NET MAUI взяты из статей владельца; в них даты разные (Preview 4/6/7, GA — ноябрь 2026); перед стартом эпика 3 — свериться с текущими релиз-нотами MAUI.
