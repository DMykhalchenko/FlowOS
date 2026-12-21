# .NET 11: инвентаризация DB-риска (Д-0, #11856)

Trace ID: TRC-ARCH-NET11-DB-001

Снимок на 19.12: `FlowOS` `3c37555f`, стенды по `flowos-ops` `e2d78dc64`. Пункты Д1–Д12 — из `docs/planning/milestone-net11-blazor-hybrid.md` §6.4. «Найдено» значит «у нас есть то, что изменение затрагивает». Поведение .NET 11 здесь не измерялось.

## Где и что настроено

- **Миграции.** `src/Web/FlowOS.Web/Program.cs` вызывает `MigrateAsync` для 23 контекстов при старте; снимков модели тоже 23. `OutboxDbContext` не мигрируется и своих миграций не имеет (таблицу создаёт `PlatformDbContext`).
- **Четыре контекста с `SetApplicationName("FlowOS")`** (Integrations, Messenger, Payments, Practitioner; мигрируются там же) задают имя приложения **Data Protection**, а не `Application Name` подключения Npgsql. Это уточняет Д2 в плане.
- **`Application Name` подключения** задаёт только `OutboxNotifyListener` (`flowos-outbox-listener`). Именованных `NpgsqlDataSourceBuilder.Name` нет.
- **`Multiplexing`** в `src`, `pro`, `deploy`, `compose.yaml` и файлах стендов не найден.
- **Строки подключения** `ConnectionStrings__Platform` и `__Integrations` собираются в `compose.yaml` стендов из `POSTGRES_*`, без `Multiplexing` и `Application Name`. В хранилищах секретов staging и prod нет ключей с такими именами и ключей `ConnectionStrings__*` (смотрели только имена ключей, `flowos secrets keys`).
- **Grafana.** Метрики Npgsql экспортируются (`AddMeter("Npgsql")`, `ObservabilityExtensions.cs`). В дашбордах и алертах, заведённых из репозитория (`flowos-ops`, `deploy/flowos/*/observability/grafana`), `pool.name`, `db_client_connection` и `application_name` не найдены. Дашборды, созданные вручную в самой Grafana, не читались.

## Д1–Д12

| № | Итог | Что именно | Куда дальше |
|---|---|---|---|
| Д1 `Multiplexing` | не найдено | ни одного вхождения в коде и настройках стендов | собрано на net11.0 в Д-1 (#11857): ни одного `Multiplexing` в коде |
| Д2 метка пула | найдено | имя пула не задано, метрики Npgsql идут в мониторинг; запросов по этой метке в репозиториях нет | сделано в Д-2 (#11858): `FlowOsNpgsql.DataSource` — один именованный источник на строку подключения (`flowos-<база>`); имя не содержит хоста и пароля; тест `FlowOsNpgsqlTests`, охрана `NamedNpgsqlDataSourceGuardTests` |
| Д3 `Npgsql.DependencyInjection`, large objects | не найдено | пакета нет в `Directory.Packages.props`, `NpgsqlLargeObject*` не используется | Д-1: сборка |
| Д4 PostgreSQL 16 по умолчанию | совпадает | `postgres:16-alpine` в `compose.yaml`, тестах и стендах demo, staging, prod | Д-2: тест на версию |
| Д5 `40001` / `40P01` → `DbUpdateConcurrencyException` | найдено | 36 файлов упоминают это исключение, 29 `catch`; 80 строк с `TrySaveConcurrentlyAsync`; `IsolationLevel` и коды `40001` / `40P01` не используются | Д-5 |
| Д6 `MigrationsNotFound` | не найдено | все 23 мигрируемых контекста имеют снимок модели; `OutboxDbContext` не мигрируется | проверено в Д-3 (#11859): на net11.0 чистая база мигрируется целиком, 24 контекста current, ошибок нет |
| Д7 ID миграции в снимке | найдено | 23 снимка, 517 `*.Designer.cs` | Д-6 |
| Д8 split-запрос | найдено | один: `ActOccurrenceRepository.cs` | Д-7 |
| Д9 JSON owned-типов | найдено | два маппинга `ToJson` в `PlatformDbContext` (`steps`, `changes`), не семь: остальные вызовы `.ToJson()` — метод домена; 39 строк `ComplexProperty` / `ComplexCollection` | Д-7 |
| Д10 `dotnet-ef` | найдено | инструмент 10.0.16 с `rollForward: false`, `Design` 10.0.16; `EFOptimizeContext` не используется | Д-1 |
| Д11 откат enum / range / collation | не найдено | `HasPostgresEnum` и `HasPostgresRange` нет; есть только `HasPostgresExtension("btree_gist")` | не затрагивает |
| Д12 `ExecuteSqlInterpolatedAsync` | не найдено | вызовов не осталось (#11151); блокировки идут через `ExecuteSqlAsync`; на настоящем Postgres их проверяют `HallWindowLockTests` (ожидание) и `WaitlistJoinReproTests` (параллельные записи на один слот) | Д-4: объём задачи пересмотреть, замена уже сделана |
