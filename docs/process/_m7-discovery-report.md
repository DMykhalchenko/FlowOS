# M7 Discovery Report — Student Feed (лента ученика)

Дата: 2026-06-16  
Источник: `_m7-discovery-prompt.md`  
Метод: grep по `src/`, `tests/`, `docs/`, миграциям; факты из живого кода, не из диаграмм.

---

## 1. Teacher↔student relationship в коде

**НЕ НАЙДЕНО.** `IPlatformOwned` сущности для связи учитель↔ученик не существует.

В `src/Modules/` только два `IPlatformOwned` агрегата:
- `PractitionerProfile` — один профиль на платформенного актора
- `TrustLedger` — один леджер на платформенного актора

Оба актор-скопированы (не edge-сущности). Directed-edge агрегата (teacher→student, student→teacher) нет ни в одном модуле.

**Спека**: RES-009 в `docs/product/trust-mechanism-spec.md` описывает хранение связи на платформе (`IPlatformOwned`, без `TenantId`, два независимых ребра). Спека полная — реализация не начата.

---

## 2. Слот↔учитель (главный вопрос)

### Поля `ScheduleSlot`

```
Id: ScheduleSlotId
TenantId: TenantId          ← привязан к студии, НЕ к практику
Title: string
TimeRange: TimeRange         (StartUtc, EndUtc)
Capacity: int
Status: ScheduleSlotStatus   (Draft, BookingOpen, Cancelled)
```

`PractitionerActorId` отсутствует. В `Booking` и `BookingCreated` — тоже нет.

### `StudioCollaboration` (Practitioner module)

```
Id: CollaborationId
TenantId: TenantId
PractitionerActorId: PlatformActorId
ProfileId: PractitionerProfileId
Status: CollaborationStatus   (Invited, Active, Paused, Ended, Declined, Withdrawn)
PorukaGranted: bool
```

Связывает практика со **студией** (TenantId), НЕ с конкретным слотом.

### `docs/domain/intent-commitment-event-spec.md`

Существует (194 строки). Определяет:
- Stage 2 — Commitment: `CommitmentMade`, `CommitmentCancelled`
- Stage 3 — Occurrence: `OccurrenceConfirmed`, `OccurrenceSignalled_NoShow`
- Stage 4 — Trust-signal → TrustLedger

В коде: ни один из этих событий не реализован. Нет production endpoint, нет handlers для CommitmentMade / OccurrenceConfirmed. Epic #452 разблокирует.

### Вердикт: **ПРОБЕЛ**

Ответа на вопрос «кто ведёт конкретный слот?» нет ни в коде, ни в спеке в части механики. Три варианта закрыть:

| Вариант | Что делать | Влияние |
|---------|-----------|---------|
| A | Добавить `PractitionerActorId` в `ScheduleSlot` | Меняет агрегат Scheduling; минимально |
| B | Intent/Commitment (Epic #452): Commitment практика на слот | Правильно по trust-модели; крупнее |
| C | Новый агрегат `ClassInstance` / `SlotSession` (платформенный) | Наиболее изолировано; наибольший объём |

---

## 3. Кросс-тенантный запрос слотов

### Сигнатуры (подтверждены)

```csharp
// IScheduleSlotRepository
Task<IReadOnlyList<ScheduleSlot>> GetBookingOpenByTenantIdsAndDateRangeAsync(
    IReadOnlyList<TenantId> tenantIds,
    DateTimeOffset from,
    DateTimeOffset to,
    CancellationToken cancellationToken)

// Query record
public sealed record GetPractitionerCalendarQuery(
    IReadOnlyList<TenantId> TenantIds,
    DateTimeOffset From,
    DateTimeOffset To)
```

### Как получаются TenantIds

В `PractitionerScheduleEndpoints.cs`:

```csharp
var collaborations = await collaborationsHandler
    .HandleAsync(new GetCollaborationsByActorQuery(actorId.Value), ct);

var tenantIds = collaborations
    .Where(c => c.Status == "Active")
    .Select(c => new TenantId(c.TenantId))
    .ToList();
```

Источник: активные `StudioCollaboration` записи практика → список студий → запрос слотов.

**Ограничение**: слоты возвращаются без атрибуции практика внутри студии. «Какой практик ведёт этот слот» — не отвечается (см. п. 2).

---

## 4. Trust-леджер

### TrustLedger

**РЕАЛЕН** (не заглушка).

- `src/Modules/Practitioner/FlowOS.Modules.Practitioner.Domain/TrustLedger/TrustLedger.cs`
- EF-конфигурация: `TrustLedgerConfiguration.cs` ✓
- Миграции: `20260605174739_AddPractitionerPlatformSchema`, `20260613180746_DropTrustLedgerCurrentMilestone`, `20260613212244_AddTrustEntryWeightVersion` ✓
- DbSet `TrustLedgers` в `PractitionerDbContext` ✓

### TrustLedgerEntry (поля)

```
Id: TrustLedgerEntryId
ActType: TrustActType
BaseDelta: decimal
Multiplier: decimal            ← заморожен на 1.0 по DEC-027
Subjects: IReadOnlyList<TrustSubjectRef>
Signaller: TrustSubjectRef
OccurredAt: DateTimeOffset
WeightVersion: WeightConfigVersion

// Вычисляемое (инвариант §5: не-отрицательное)
EffectiveDelta => Math.Max(0m, BaseDelta * Multiplier)
```

### TrustSubjectRef.Opaque

**НЕОБРАТИМ** (приватность по DEC-022).

- `From(PlatformActorId)` — вход на границе (живой PlatformActorId → opaque Guid)
- `FromStored(Guid)` — только rehydration из персистентного слоя
- Комментарий в коде: "must never be assumed to join to a person row (DEC-022)"
- `Guid.Empty` — зарезервирован как sentinel стирания

Из актов в леджере нельзя вывести личность субъекта → леджер не даёт «список учеников практика».

### AppendActEntryHandler

- `src/Modules/Practitioner/FlowOS.Modules.Practitioner.Application/Commands/AppendActEntryCommand.cs` ✓
- Реален: находит леджер по ActorId, резолвит base_delta из конфига, вызывает `ledger.AppendActEntry(...)`, сохраняет через `EfTrustLedgerRepository`
- **Нет production endpoint** — "No production endpoint maps this command in M6; M7 emits them"

### TrustLedgerSummaryDto

**ГОТОВ к использованию.**

```csharp
// TrustLedgerSummaryDto
Guid Id · Guid ActorId · decimal Balance · int EntryCount
```

Запрашивается через `GetTrustLedgerHandler` по `PlatformActorId`. Сырой список записей не экспонируется (§7 приватность).

---

## 5. LearningPaths

`Enrollment` (`ITenantOwned`): ClientId · TenantId · LearningPathId · Status (Active, Withdrawn, Completed).

Полностью тенантный. Не пересекается с кросс-тенантной лентой. ✓

---

## A. Слот↔учитель — итог

**ПРОБЕЛ.** Архитектурно не решено. Три варианта выше (п. 2). Блокирует Function #1 из RES-009.

---

## B. Студент как platform actor

**НЕ СУЩЕСТВУЕТ.**

- `StudentFacet`, `FacetType.Student` — не найдено
- `FlowOSUser` — нет facet для студента
- Студент сейчас = `CRM.Client` (`ITenantOwned`, ClientId, нет PlatformActorId)
- Нет платформенного identity для ученика → ребро «student→teacher» из RES-009 не имеет source-вершины

Это фундаментальный пробел: без student-как-платформенного-актора relationship-граф нереализуем.

---

## C. Готовность источников ленты

| Источник | Статус |
|----------|--------|
| Кросс-тенантные слоты по списку TenantId | **ЕСТЬ** (но без атрибуции практика — пробел слот↔учитель) |
| ContentPage.AuthorId (контент практика кросс-тенантно) | **НЕТ** поля автора в ContentPage |
| TrustLedgerSummaryDto (репутационный сигнал) | **ГОТОВ** — queryable по PlatformActorId |

---

## D. Кросс-модульные reads сегодня

Единственная точка агрегации — `PractitionerScheduleEndpoints.cs` (Web):

1. Fetch active collaborations (Practitioner module)
2. Extract TenantId list
3. Query slots (Scheduling module)
4. Compose `PractitionerCalendarDayDto`

Нет read-model слоя, нет агрегирующего модуля, нет проекций. Композиция — ad hoc в HTTP-хендлере. Для ленты (slots + trust + content + relationships в одном view) этот паттерн не масштабируется.

---

## Карта «что есть / что строить»

| Компонент | Статус |
|-----------|--------|
| Relationship aggregate (teacher↔student directed graph) | **НЕ НАЧАТ** |
| Slot↔teacher attribution | **ПРОБЕЛ** (три варианта в п. 2) |
| Студент как platform actor (PlatformActorId + facet) | **НЕ СУЩЕСТВУЕТ** |
| Кросс-тенантный запрос слотов по TenantId | **ЕСТЬ** |
| Slot.PractitionerActorId | **ОТСУТСТВУЕТ** |
| ContentPage.AuthorId | **ОТСУТСТВУЕТ** |
| TrustLedgerSummaryDto | **ГОТОВ** |
| Cross-module aggregation layer / read-model | **НЕТ** |
| AppendActEntryHandler | **ГОТОВ** (нет production endpoint) |
| Intent/Commitment в коде | **НЕ НАЧАТ** (спека есть) |

---

## Рекомендация по первому вертикальному срезу

Минимум, проверяющий `relationship(student→teacher) × slots(teacher, host)`:

**1. Relationship aggregate** — новый `IPlatformOwned` агрегат с двумя направленными рёбрами. Логично в новом модуле `Relationships` или как расширение Practitioner. Два независимых ребра (teacher→student, student→teacher) хранятся явно.

**2. Слот↔учитель** — добавить `PractitionerActorId` в `ScheduleSlot` (вариант A, наименее инвазивный). Это разблокирует запрос «слоты моего учителя». Решение по вариантам A/B/C — доменное решение для чата, не для этого отчёта.

**3. Студент как platform actor** — активировать facet через Practitioner модуль (аналогично PractitionerFacet). Без этого source-вершина ребра student→teacher отсутствует.

**4. End-to-end запрос**: student (PlatformActorId) → teacher relationships → active collaborations teachers → slots in those studios WHERE slot.PractitionerActorId = teacher.PlatformActorId → feed.

Этот срез доказывает три архитектурных блока, без которых лента не строится:
- cross-module boundary (Practitioner ↔ Scheduling ↔ Relationships)
- platform-scoped identity для обоих акторов (teacher + student)
- relationship-driven query (не tenant-driven)
