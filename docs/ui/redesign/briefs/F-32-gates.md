# Заготовка ТЗ · F-30 · F-31 · F-32 (+F-33, F-34) · Гейты (T1)

Trace ID: N/A (исследовательский отчёт, не канон) · Снято: 2026-10-12 · Ветка `fix/bug-landing-html-ships-the-reconnect-ban-7236` @ `9076ad003`
Источники: `../registry/F-system-offroute.md` §3, `../registry/A-feed-calendar-sheets.md` §5.6, CI §4a.3. Ссылки без префикса — от `src/Web/FlowOS.Web/Components/`. Тир T1: гейты на ключевом пути, D10/R13 снимает гейт ученика (#6959).

## 1. Назначение
Пять гейтов, перекрывающих приложение до заполнения профиля: ключ аккаунта (F-30, DEC-116 (ruling 3 is DEC-117's), #5137), имя нового аккаунта (F-31, DEC-121 (its SMS-only ruling 2 is DEC-122's), `?gate=new-account`), дисциплины ученика (F-32, #6959), дисциплины практика (F-33), дисциплины простора (F-34); бизнес-гейт «окно записи» (F-35, не онбординг). Ракурс own, auth.

## 2. Данные
| Гейт | Файл:строка | Блокирует | Ведёт | Хранилище |
|---|---|---|---|---|
| Ключ аккаунта | `Layout/MainLayout.razor:393-440`, `Components/ShellGateState.cs:24` | без подтверждённого телефона | `/settings?active=security` | аккаунт |
| Имя | `Pages/Settings/SettingsPage.razor:311-312` | аккаунт по телефону без имени | `/settings?active=profile&gate=new-account` | аккаунт |
| Дисциплины ученика | `Layout/StudentMeLayout.razor:37-49`, `SettingsPage.razor:323-326` | «чистый» ученик (не Teacher/Host) | `/settings?active=disciplines` | `StudentProfile.DisciplinePreferences` (`StudentProfile.cs:19`) |
| Дисциплины практика | `Layout/PractitionerGateLayout.razor:32-41` | Teacher, профиль `Draft`, 0 дисциплин | `/settings?active=teach-disciplines` | профиль |
| Дисциплины простора | `Layout/AdminDisciplineGateLayout.razor:36`, `AdminDisciplinesSettingsBody.razor:97` | Host без `place_characteristics` | `/settings?active=space-disciplines` | tenant |

## 3. Действия
Ученик: «Зберегти й активувати» (`StudentDisciplinesSettingsBody.razor:38-45`, `SubmitGateAsync :106`); препод: `SubmitGateAsync :118` + `ActivateProfileAsync :126` + редирект `/practitioner/profile :129`; простор: док `Dock.Enter :115` → `/admin/crm :39`. Док блокируется `ShellGate.HardGateActive` (`MainLayout.razor:111`, `FlowDock.razor:28` Locked).

## 4. Состояния
Что видит новичок без дисциплин **после** снятия гейта ученика — вопрос: Discover при пустом фильтре возвращает `[]` (`Feed/PractitionerDiscoveryFeedSource.cs:61`; `Feed/DefaultActiveFeedStore.cs:471-487` — жёсткий фильтр #2500); «сужение называет себя» (`page-canon.md:229-233`) требует текст.

## 5. Адаптив
Как у `/settings` (бриф C-01); гейт — полноэкранное тело настроек; 844×390 и 1440 не покрыты.

## 6. Что меняет v3.1 (по решениям D12)
| Код | Было → станет | Решение |
|---|---|---|
| Гейт ученика | снят; дисциплины = сохранённое состояние фильтра аккаунта (#6959) | HO-D10 (DEC-184) |
| Приземление | гейты имени и дисциплин → `/profile?edit=<раздел>` | D12-G5 (DEC-193) |
| P6 | пустой фильтр называет себя (строка + «Скинути») | D12-B6 |
| Гейты Teacher/Host | остаются (другой смысл) | CI §6.2 |

## 7. Конфликты и зависимости
Что сломается/перенастроится при снятии гейта ученика: `StudentMeLayout.razor:37-49`, `Pages/Student/_Imports.razor:2` (остаётся layout), `SettingsPage.razor:323-326` и ветка `GateKind.Disciplines` для ученика, `StudentDisciplinesSettingsBody.razor:18,38-45,106-117` (режим `GateActive`), док не Locked, тесты `StudentDisciplinesHardGateTests.cs:31–48`, `StudentProfileOnboardingTests`, `StudentOnboardingState`, `NavDockThreeKeysGuardTests`, харнесс `claims.js passDisciplinesGate` (`.claude/skills/verify/scripts/_cdp.js:267-284`; в `tests/` не найден). Teacher/Host-гейты другого смысла и остаются (CI §6.2); `AdminDisciplineGateLayout` ещё в `Scheduling/_Imports.razor:2` (A-06/A-07). Спека `docs/ui/pages/settings/spec.md:26,326` (backlog). Другие читатели предпочтений: аура (`ProfileHeroClient.cs:174-181`), `DemoStudent*Scenario`; подписчиков события `StudentDisciplinePreferencesSet` не искали.

## 8. Новые строки локализации
Текст пустого состояния Discover без дисциплин («Оберіть дисципліни, щоб…» — формулировка за владельцем); «Скинути».

## 9. Открытые вопросы (после D12)
- **Остаток Q32** — что видит новый ученик в «Досліджуйте» при пустом фильтре (сегодня `[]`).
- Куда в `/profile?edit=` приземляет гейт дисциплин практика и простора (разделы не названы).

## 10. Что нарисовать (артборды)
**Волна 2:** пустое «Досліджуйте» нового ученика; карточка выбора дисциплин; гейт имени на профиле; док Locked.

## 11. Данные для макета
Новый ученик без дисциплин создаётся в прогоне (в сид не входит); `mock.student` — для состояния «с дисциплинами».
