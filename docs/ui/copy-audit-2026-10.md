# UI Copy Audit — Internal Jargon and Inconsistent Terms (2026-10)

> **Scope:** user-facing Ukrainian strings (`SharedResource`, `PublicResource`, `AdminResource` `.uk.resx`, `ValidationMessages`) and hardcoded markup text. Product-language rules live in [`design-policy.md`](design-policy.md) → *Product Language and Terminology*; this document is a **findings and proposals** register, not canon. Nothing here changes copy until the owner rules on §1.

Trace IDs: N/A
Related: #7185 (this audit), #6941 (vocabulary epic), #6957, #6978 (touch the same «простір»/online wording)

## Method and limits

- Four read-only passes, each reading **every** entry of its slice: `AdminResource` lines 1–3800, `AdminResource` 3800–7558, `PublicResource` (1642 keys), `SharedResource` (671) + `ValidationMessages` (15; clean) + a grep of `.razor` for hardcoded text.
- Rubric: a practitioner or student who never read the docs must understand the string; copy says what the user can do, not how the system is built; one concept = one word; no code identifiers, raw IDs or English leftovers.
- **"Who sees it" is inferred from the key prefix**, not traced into the `.razor` for every row. Verify the surface before changing a string.
- `AdminResource` slice boundary: `IntegrationsSettings.Cap.Analytics` (just above line 3800) was in neither pass.
- The trigger string — `FeedAssist.CreateVenueless.Title` «Провести подію без простору» — is in `PublicResource.uk.resx`; its siblings are `EventMode.Solo/Studio` (Shared), `CreateVenuelessEvent.FormAria`, `EditVenuelessEvent.FormAria` (Admin) and `Practitioner.NoStudio` «Без простору» (Public).

## 1. Vocabulary rulings needed (the owner decides; everything in §2 follows from these)

| # | Concept | Words in use today | Recommendation |
|---|---|---|---|
| V1 | The organisation a teacher joins / owns | простір, студія, хост, навчальний простір, робочий простір | **простір** is the ratified term; **do not swap it back to «студія»** *(owner ruling 2026-10-08: «Простір» replaced «Студія» on purpose — the product grew from personal in-person practices to online classes and more disciplines, and «студія» no longer fits; the leftover «студія» strings are the stale ones).* Policy: **minimise the word** — rephrase the sentence so it is not needed; keep «Простір» only where it names the entity (switcher, nav, role label), decided by context, not by a rule. Drop «хост» and «робочий простір» as before |
| V2 | The physical room inside it | кімната, приміщення, зал, простір, місце | **кімната** for the room; «Оренда кімнати» for the lease family; «зал» only if a hall is meant |
| V3 | The thing that is taught | подія, заняття, слот, сесія, урок, клас, візит | **заняття**. Keep «подія» only for a one-off outside a studio if that distinction is wanted; drop слот / сесія / урок |
| V4 | Taking a seat | запис, бронювання, заявка, запитано | **запис / записатися** |
| V5 | Teacher | викладач, вчитель, учитель, практик, ведучий, організатор, хост | **викладач** (public-facing); «практик» only if the product keeps it as a brand term |
| V6 | Student | учень, студент, клієнт, учасник | **учень** for a person who learns; **клієнт** only in studio-admin/CRM contexts; **учасник** for a generic roster |
| V7 | Waiting list | черга, список очікування, у черзі | **список очікування** |
| V8 | Trust vocabulary | реєстр довіри, акти практики, зміцнила/послабила, сигнал, поручитися | Describe as «довіра зросла / знизилась» and «відгук»; «Моя репутація» for the ledger page; decide if «поручитися» stays |
| V9 | Connect / disconnect | підключити / під'єднати / відключити / від'єднати | **підключити / відключити** |
| V10 | Account | акаунт, обліковий запис, профіль | **акаунт** (login), **профіль** (public page) |
| V11 | Gamification | гейміфікація, досягнення | **Досягнення** |
| V12 | Feed / "actual" / schedule | стрічка, актуальне, розклад, графік | one name per surface; **Розклад** for the schedule |
| V13 | Platform "lead" | лід, заявка, запит, пропозиція | **заявка** (platform staff only) |

## 2. Proposed replacements

Format: key — current → recommended. Columns of rejected alternatives are in the raw passes (kept in the issue thread).

### 2.1 The reported button and its family (V1, V3)

| Key | Current | Recommended |
|---|---|---|
| `FeedAssist.CreateVenueless.Title` | Провести подію без простору | **Створити подію** *(owner ruling 2026-10-08: shorten to the generic verb — «Створити подію» / «Додати подію» — because the specifics (studio or own address) are chosen inside the form by `EventCreateModeSwitch`)* |
| `EventMode.Solo` / `EventMode.Studio` | Без простору / У просторі | **Superseded by #7208 (owner ruling 2026-10-08): the control is «Організатор»** with the studio's name and the person's own name as segments — see `docs/ui/components/EventCreateModeSwitch/spec.md`. The row below is kept as history: *(describe where, not whose; the code comments in `EventCreateModeSwitch.razor` and `CreateSlotPage.razor` still say «У студії / Без студії» — stale, update with the pass)* |
| `EventMode.SoloLocked` | лише заняття | **Removed by #7208:** the personal organiser's form simply does not offer series or masterclass |
| `CreateVenuelessEvent.FormAria` / `EditVenuelessEvent.FormAria` | Створення / Редагування події без простору | …події з власною адресою |
| `CreateVenuelessEvent.Location` | Адреса * | Де відбудеться * |
| `Practitioner.NoStudio` | Без простору | Show nothing, or «За власною адресою» |
| `VenuelessBooking.*` | «подія» | «заняття» |
| `Home.RoleEntryHost` / `Home.HeroTitleLine3` | Маю простір для навчання / Ваш простір. | Приймаю учнів у себе / Ваша практика. |

**Consequence of the ruling:** «подія» stays as the umbrella noun for this creation flow, so V3 below is narrowed — «заняття» for a class that has a studio/room, «подія» for the create-flow entry point and the venue-less form. Check that the entry point does not now duplicate `FeedAssist.Create.Title` «Створити заняття» next to it (one verb, one noun per card).

**To check:** `CreateSlot.Hall` / `CreateSlot.SpaceRequired` make a room mandatory in the studio form; confirm the venue-less route is the only way around it, otherwise the button contradicts the form.

### 2.2 «Простір» — minimise and rephrase, no mechanical pass (V1)

*Owner ruling 2026-10-08: do not replace «простір» with «студія» (see V1). There is no template fix; rewrite each place so the word is not needed, and keep it only where the entity itself is named. Proposals below are candidates — the exact wording of the exceptions is the owner's.*

**Keep (the entity is the subject; context decides):** `Header.Studio`, `Space.Studio`, `Space.Spaces` «Ваші простори», `Nav.Platform.Studios`, `Header.NoStudio` «Простір не вибрано», the role label in `TrustLedger.Role.*` / `TrustReflection.Role*` / `Detail.RoleStudio`, `Facet.Host` → «Власник простору».

**Rephrase so the word goes away:**

Shared: `Nav.StudioSettings` → «Налаштування» (the nav group already shows where you are); `Space.Active` → «Поточний»; `Activate.Studio.Title` «Простір / Хост» → a verb phrase, e.g. «Приймати учнів у себе»; `Notifications.Spaces.Title` → «Сповіщення за джерелами»; `PrivacySettings.ConfirmDeletionBody` «не лише цей простір» → «не лише тут, а й усюди у FlowOS»; `WhatsNew.FilterStudio` «Просторам» → «Для власників»; `Error.BoundaryBody` «робочого простору» → «на головну»; `PaymentsSettings.Timing*` «Оплата в просторі» → «Оплата на місці».

Admin: about **45 `*.ForbiddenBody`** («Щоб керувати клієнтами, спершу оберіть простір.») → one template «Спершу оберіть, де ви працюєте, у меню вгорі», with a button to the switcher *(the switcher label is a kept exception, so the template may also say «простір» once — owner's call)*; `Settings.StudioLabel` / `Settings.Intro`; `StudioSettings.Eyebrow`; `Payments.StudioLabel`; `Plans.Lead`; `Practitioners.*` → read each in its page and drop the noun where the page title already carries it; the ~14 platform `*.DeniedBody` «Лідами керує платформа, а не простір» → «Ця сторінка лише для команди FlowOS».

Public: `Register.DefaultStudioName` «Мій простір» → «Моя практика»; `Directory.*` «навчальні простори» → «де навчають» / «Куди піти вчитися»; `Booking.PayAtStudio` / `Booking.Pay.Failed` «Оплата в просторі» → «Оплата на місці» (`Detail.PayFactAtStudio` already says it); `SignIn.Error.*Disabled` «для цього простору» → drop; `TenantUnavailable.*`, `Schedule.SpaceAndBookingOpenAt`, `Pricing.Free.Cap2` «піти з простору» → rephrase without the noun; `Forbidden.BackToWorkspace` → «Назад до стрічки».

### 2.3 The room (V2)

| Key | Current | Recommended |
|---|---|---|
| `QuickAdd.HallTitle` / `CreateSlot.AddHallCta` | Новий простір / Додати простір | Нова кімната / Додати кімнату |
| `HostOnboarding.Step4.Title` / `SpaceName` / `Submit` | Назвіть свій перший простір / Назва простору / Відкрити | Назвіть свою першу кімнату / Назва кімнати / Створити кімнату *(same flow, Step 1 uses «простір» for the studio)* |
| `Spaces.PageTitle` | Мої кімнати *(it lists spaces)* | Де я викладаю |
| `Feed.GroupLeasedHalls` / `HostLeasesPropose` | Оренда приміщень / Запропонувати приміщення | Оренда кімнат / Запропонувати кімнату |
| `ProposeHostLease.WholeVenue` / `State.HostLease.WholeVenue` | Увесь простір | Усі кімнати |
| `CreateSlot.MeetingLink` | Посилання на кімнату *(online)* | Посилання на онлайн-зустріч |

### 2.4 Class / event / slot / session (V3)

`CreateSlot.Title` «Нова подія» vs `ScheduleList.NewSlot` «Новий слот» vs «Створити заняття» → **Нове заняття**. `Table.Slot` «Слот» → «Заняття». `Spaces.TakeSlot/Claim` «Взяти слот / Взяти» → «Вести це заняття». `Spaces.Unclaimed` «Викладача не призначено» → «Ще без викладача». `Spaces.OpenSlotsEmpty`, `ScheduleList.*`, `CreateBooking.AtCapacity`, `Waitlist.*` («слот» in ~20 keys) → «заняття». `Feed.AddEvent` → «Додати заняття». `Calendar.Empty` → «У цьому місяці немає занять.» `SessionInterest.CreateSession/OpenSession` → «Створити/Відкрити заняття». `CreateMembershipPlan.CoversIndividual` «Індивідуальні сесії» → «Індивідуальні заняття». `LearningPathEditor.StepLesson` «Урок» → «Заняття». `Feed.EventTypeIndividual` → «Індивідуальне заняття». `Picker.SlotLabel` «Подія» → «Заняття». `Feed.SectionClasses` «Графік» → «Розклад».

### 2.5 Role words (V5, V6)

`Space.Teacher` «Вчитель» → «Викладач»; `Activate.Teacher.Action` «Стати вчителем» → «Почати викладати»; `FeedAssist.Student.TeachTitle` «Спробувати як Учитель» → «Почати викладати»; `FeedAssist.Student.HostTitle` «…або як Хост» → «Приймати учнів у себе»; `Home.B3Role3` «Хост» → «Власник простору»; `Conversion.DoneBody` «хостів» → rephrase without the noun; `TrustLedger.Role.Host/Student` → «Простір / Учень» (kept exception); `TrustReflection.Role*` / `Detail.RoleStudio` «Простір» → keep; `Settings.Row.RolesNone` «Студент» → «Учень»; `SessionInterest.StudentFallback` → «Учень»; `Discover.Title/Empty`, `PractitionerPublic.Role*` «практик» → «викладач»; `Profile.CreateTitle` «профіль практика» → «профіль викладача»; `Detail.HostToo`, `Detail.RosterHost*` «організатор/хост» → одна форма.

### 2.6 Trust, ledger, billing, platform jargon (V8)

| Key | Current | Recommended |
|---|---|---|
| `TrustLedger.PageTitle/Title`, `Feed.TrustOpenTitle` | Реєстр довіри | Моя репутація *(or «Історія довіри»)* |
| `TrustLedger.ActsRecorded.*`, `Feed.ViewTrustHistory` | акт / Історія актів | Історія |
| `Feed.TrustEarnedHint` | …акти практики… | Довіра зростає, коли ви проводите заняття, залишаєте відгуки й берете на себе спільну відповідальність |
| `Feed.TrustBelowFloorHint`, `TrustLedger.BelowFloorHint` | Довіра лежить на нулі. Останні акти послабили її… | Рейтинг на мінімумі. Нові позитивні дії спершу компенсують попередні втрати *(or show just «Довіра: 0»)* |
| `TrustReflection.SavedMessage` | ваш сигнал збережено | вашу відповідь збережено |
| `TrustReflection.Strengthened/Weakened/Later` | Зміцнила / Послабила / Пізніше | Довіра зросла / Довіра знизилась / Відповім пізніше |
| `Email.attendance.class.closed.Body` | змініть довіру у FlowOS | скажіть, чи заняття вам допомогло |
| `Collaborations.PorukaGranted`, `Instructors.GrantPoruka` | Простір ручається / Поручитися | Студія вас рекомендує / Рекомендувати *(depends on V8)* |
| `Instructors.PorukaConfirmBody` | ставить на кін власну Довіру… реєстр довіри | Ви публічно ручаєтеся за цього викладача. Скасувати поруку не можна |
| `Pricing.Free.Cap4` | Довіра — реєстр дій | Довіра — відгуки після занять |
| `Home.FaqA6`, `Home.BarrierStep3Sub` | механізм реакції та впливу / інструмент довіри | After each class you can privately say whether your trust changed *(rewrite)* |
| `Nav.Gamification`, `Plans.FeatureAchievementsDetail`, `Pricing.Pro.Cap2` | Гейміфікація | Досягнення |
| `Nav.Crm`, `Payments.OpenClientCard` | CRM | Клієнти |
| `Notifications.Category.Transactional/Operational/Marketing` | Транзакційні / Операційні / Маркетингові | Про ваші записи й оплати / Нагадування про заняття / Новини й пропозиції |
| `Notifications.Type.SubscriptionDunning*`, `SubscriptionDetail.*Dunning` | Стягнення | Повторні списання / Автоматичні спроби списати оплату |
| `SubscriptionLedger.*Subject*` (~12 keys) | суб'єкт | клієнт / «Хто платить» |
| `Notifications.Type.OccurrenceNeedsClosing` | Заняття потрібно закрити | Підтвердьте, хто був на занятті |
| `Notifications.Type.InterestRequested` | Хтось просить вас про заняття | Новий запит на заняття |
| `Notifications.Type.LeaseProposed` | Пропозиції приміщень | Студія пропонує вам кімнату |
| `Users.Repair.*` (platform) | ключ-телефон, акаунт-переможець, звільнити ключі, привʼязка, фасет | Plain account wording (see raw pass); platform staff, lower priority |
| `PlatformIntegrations.Heading`, `Nav.Platform.Integrations` | воркери | фонові процеси |

### 2.7 Technical text leaking into forms

| Key(s) | Problem | Recommended |
|---|---|---|
| `BookingList.ReasonCodePlaceholder`, `MembershipList.…`, `ScheduleList.…`, `Collaborations.ReasonCode*`, `Common.ReasonCode` | «напр. client.request», «studio.closure», «Код причини» | «Причина (необов'язково)», placeholder «Наприклад, клієнт попросив» |
| `BookingList.BookingId/SlotId/ClassStart(Placeholder)`, `MembershipList.ColMembershipId`, `Checkout.Generated`, `Table.ClientId` | raw IDs, UTC, ISO timestamp | pick from a list; show title + local time; hide IDs |
| `Checkout.Data` / `Checkout.Signature` | LiqPay form fields | hide |
| `Notifications.ColCorrelation`, `CorrelationKey.*` | Кореляція, `booking:…` | «Про що», «Номер бронювання» |
| `ContentBlock.Cta/Embed/EmbedUrl`, `ContentBlockEditor.AltText/ImageMediaRef`, `EditContent.Seo*/Meta*/Og*`, `PlatformContentEditor.Slug*`, `LearningPathEditor.FieldSlug`, `InviteCollaboration.Handle*` | CTA, embed, URL, OG, slug, Markdown | Кнопка / Вбудоване відео чи карта / Посилання / Вигляд у пошуку / Адреса сторінки / Опис зображення |
| `TelegramSettings.Webhook/Bot`, `PaymentsSettings.Credential*` (`X-Token`, `clid`, мерчант) | provider-API terms | «Ключ бота», «Токен із кабінету monobank» + where to find it |
| `CreateClient.GdprNote`, `ClientDetail.GdprConsent` | GDPR | Клієнт погоджується на обробку даних |
| `Notifications.Telegram.NotConnected*` (7 variants) | explains how the system works | «Натисніть «Підключити», відкрийте бота й натисніть Start» (collapse variants) |
| `Attendance.StatusForbidden/NotFound` | «Заборонено», «Не знайдено» as labels | «Немає доступу», «Ще не відмічено» |
| `Attendance.Present/NoShow` | Присутність / Неявка (as buttons) | Прийшов(ла) / Не прийшов(ла) |
| `Settings.Stub.Body` | «Розділ ще в розробці» | hide until ready (`PlatformContentEditor.GuideComingSoon` «Довідка — скоро» was removed with its key, #9682) |
| `Legal.EmptyBody` | `/privacy` та `/terms` | name the pages, not paths |

### 2.8 Hardcoded English (bypasses localisation)

| File:line | Text | Recommended |
|---|---|---|
| `Components/Routes.razor:22-23` | Page not found / The requested FlowOS page is not available. | «Сторінку не знайдено» + link «На головну» |
| `Routes.razor:11,13,21` | Authorizing / Loading… / Not found | «Завантаження…» etc. |
| `Pages/Public/PlatformContentPublicPage.razor:22,28-29` | Loading… / This page could not be found. / Back to home | «Завантаження…» / «Сторінку не знайдено» / «На головну» |
| `Shared/AuthLangTheme.razor:18` | Toggle theme (visible tooltip) | «Змінити тему» |
| `Shared/FlowSkeleton.razor:5` | Loading content | «Завантаження» |
| `EditContentPage.razor:139`, `LearningPathEditor.razor:180`, `CreatePlatformContentPage.razor:87`, `EditPlatformContentPage.razor:83` | `sr-only` submit | «Зберегти» |
| `Shared/SendNotificationSheet.razor:89` | raw `NotificationChannel.ToString()` in the picker | localise through `Notifications.Channel.*` |

### 2.9 Other high-value single strings

- `Activate.Title` «Розширте свою присутність у FlowOS» → «Чим ви ще займаєтеся?»
- `Header.StudioClaimMissing` «Дані простору відсутні» → «Не вдалося завантажити дані. Увійдіть знову»; `Header.SignedOut` «Не авторизовано» → «Ви не ввійшли».
- `Spaces.Claim` «Зайняти» → «Провести тут заняття».
- `Feed.ViewBookingsInterest` / `Feed.ViewFavoritesInterest` «Інтерес» → «Запити на заняття».
- `Feed.Practitioner.RecommendDirection` «Кого кому» → «Хто кого рекомендує».
- `Feed.Practitioner.Follow` «Стежити» → «Підписатися» (surveillance connotation).
- `Calendar.ProposeNoFollowed` informal «почни… зможеш» → «Спершу підпишіться… зможете» (only informal string found).
- `Detail.Conduct/StartClass/FinishClass` three lifecycle verbs → merge.
- `Detail.CancelWarning` «вплинути на довіру» → state the consequence plainly.
- `Participants.Settlement.*` «Розрахунок / Comped / ключ «Оплатити»» → «Оплата / Безкоштовно / кнопка «Оплатити»».
- `FindSpace.*` «простори, які вітають ваші дисципліни» → «Де приймають викладачів вашого напряму».
- `HostLease.*Waived` «Прощено» → «Звільнено від оплати»; `HostLease.UseClasses` «за дозволом» → «в межах оренди».
- `Roles.Role.PlatformOwner` «Власник» → «Власник платформи» (collides with studio owner).
- `Common.Previous/Next` «Попередня / Далі» → «Назад / Далі».
- Platform-only, low priority: `Outbox.DaysAgo` «{0} дні тому» (wrong plural), `RelativeDay.*` abbreviations, `Audit.Action.platform.feedback.*` masculine verb forms, mixed apostrophes (`'`, `ʼ`, `’`).

## 3. Consistency tails

- Support contact has three names: «адміністратор платформи», «підтримка FlowOS», «служба підтримки простору» → **підтримка FlowOS**.
- Role lists: «адміністратор стійки» vs «адміністратор рецепції» (same role).
- «Оплата / Платіж / Розрахунок / Оплати» (a section called «Оплати» that is «Платежі»); verbs «зафіксувати / записати / внести / прийняти».
- «Записати» means enrol, add to waitlist, and record a payment.
- «Скасувати» / «Відкликати» / «Прибрати» overlap for cancel / withdraw / remove.
- Generic confirm buttons «Підтвердити скасування / призупинення» → name the action («Так, скасувати заняття»).
- Page names: «Контент-хаб / Контент / Мій контент» → «Сторінки»; «Медіатека / Ваше портфоліо» → «Портфоліо»; «Розрахунки / Оренда» → «Оренда».

## 4. Next steps

1. Owner rules on §1 (V1–V13). V1–V3 unblock about 80% of §2.
2. Split the approved wording into follow-up tasks by surface (Shared+navigation, Public feed/booking, Admin forms, platform pages), each as a single resx pass with the affected `.razor`/test strings updated.
3. Add the ruled terms to `design-policy.md` → *Canonical terms* so the next author inherits them; consider a guard test for banned visible words («слот», «хост»). No guard for «простір»/«студія»: per the 2026-10-08 ruling the term is kept or dropped by context, which a word list cannot judge.
