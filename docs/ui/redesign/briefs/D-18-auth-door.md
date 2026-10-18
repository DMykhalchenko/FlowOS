# Заготовка ТЗ · D-18 · D-19 · D-21…D-26 · Auth-воронка: дверь входа и сопутствующие формы (T2, дельта)

Trace ID: N/A (исследовательский отчёт, не канон) · Снято: 2026-10-12 · Ветка `fix/bug-landing-html-ships-the-reconnect-ban-7236` @ `9076ad003`
Источник: `../registry/D-public-auth.md` §4.1. Ссылки без префикса — от `src/Web/FlowOS.Web/Components/Pages/Account/`. Тир **T2** (D12, часть 3: перенесено из T1 — меняется только вид/шрифт; P1/P4 остаются вопросами, вне T1). Файл оставлен как T2-дельта по просьбе владельца (критерий §5 `surfaces-inventory.md`).

## 1. Назначение
Дверь входа `/account/sign-in` (`SignInPage.razor:9`, D-18; DEC-121 «одно поле на двери», DEC-158 ключ в потоке), шторка email `.auth-sheet` (`:221-247`, D-19), добор регистрации (D-21 `CompletePhoneSignupPage.razor:2`, D-22 `CompleteFacebookSignupPage.razor:2`), восстановление (D-23 `ForgotPasswordPage.razor:2`, D-24 `ResetPasswordPage.razor:2`), Telegram-ожидание (D-26 `TelegramSignInWaitingPage.razor:11`). `AccountLayout`, anon, guest. Входы: «Увійти» отовсюду; `/account/register` → `/account/sign-in?mode=register…` (D-20); контекст (`invite`, `_bookingContext`, `_intent` `:38-70`).

## 2. Данные (поля)
Номер `FlowLineField Name=PhoneNumber Type=tel Autocomplete="tel webauthn"` (`:128-135`; passkey внутри поля и на ключе `data-passkey-key :141`) → код `FlowLineField Name=Code` `one-time-code`, 6 цифр (`:76-109`) → «другие способы» `.auth-prov` (`:156-206`): Email (шторка: `Email`, `Password`, «Забули пароль?», POST `/account/login`), Telegram (только `SmsChannel.IsConfigured`), Google/Facebook (`<a>`, если схема зарегистрирована). D-22: сырой `<input type=email>`; D-23: три формы (email / телефон / код), переключатель — ссылка `MethodToggleHref`; D-24: одно поле + скрытые токен/email. Подвал: `AuthLangTheme`, согласие `/terms`+`/privacy` (`:364-376`).

## 3. Действия
Одно primary на экране. **Две модели ключа**: в потоке под полем (`AuthSubmit`: D-18, D-21, D-22, D-23, D-24) и док `AuthDock` (fixed на мобиле, статичен ≥768, `app.css:417-`: D-25 verify-email, D-26, D-28 sign-out, D-29 tenant-unavailable, D-31 онбординг). Коммит: POST формы (`FormAction :352-356` → `/account/sign-in/phone` либо `/account/telegram-signin/start`).

## 4. Состояния
Номер → код (`?phase=code`); потеря Telegram-сессии → `/account/sign-in?error=telegram_session_lost` (`TelegramSignInWaitingPage.razor:118,:152`); ошибки баннером (`SignInErrorBannerTests`); отказ «телефон занят» открывает шторку email (`SignInPhoneHeldRefusalOpensEmailSheetTests`).

## 5. Адаптив
390 — канон (`docs/ui/pages/account/sign-in/spec.md`, washi-done); `.auth-dock` статичен в карточке ≥768; 844×390 и 1440 — не покрыты.

## 6. Что меняет v3.1 (по решениям D12)
| Код | Было → станет | Решение |
|---|---|---|
| Контролы | главный ключ двери — текст цвета `--take` без заливки (по канону §3) | D12-Q45 (DEC-195) |
| P4 | `AuthDock` — отдельный примитив воронки, вне P4, выровнен визуально | D12-E1 (DEC-191) |
| P1 | email-шторка входа подпадает под R5 | D12-A1 (DEC-187) |
| P8 | заголовки — `--display` | D12-H2 |

## 7. Конфликты и зависимости
Устаревшие комментарии: `SignInPage.razor:4-6` («DEC-157 dock is ONE key» vs DEC-158), `ForgotPasswordPage.razor.css:57`, `ResetPasswordPage.razor.css:44` («Submit is now the shared AuthDock»). Тесты: `SignInDoorChannelsTests`, `SignInBookingContextTests`, `SignInIntentLineTests`, `SignInErrorBannerTests`, `SignInPhoneHeldRefusalOpensEmailSheetTests`, `AuthFunnelInFlowKeyTests`, `AuthFunnelLangThemeTests`, `AuthProviderButtonsTests`, `AuthConsentFooterLinksTests`, `RegisterFormStateTests`; `AuthMethodChooserGuardTests`, `AuthProviderIconSizeGuardTests`, `AuthCaptionKeyboardGuardTests`, `PublicFunnelLandingLayoutGuardTests`; E2E `SignInTests`. Дисциплины ученика — не здесь (бриф F-32).

## 8. Новые строки локализации
Не ожидаются (P8 — шрифтовая смена).

## 9. Открытые вопросы (после D12)
- Три ключа `AuthDock` в онбординге (`HostOnboardingPage.razor:39-58`) vs «до двух ключей» — E1 выводит `AuthDock` из P4, но не ограничивает число ключей.

## 10. Что нарисовать (артборды)
Тир **T2** (дельта). **Волна 1:** артбордов нет. **Волна 2:** дверь шаг 1 светлая/тёмная (ключ без заливки); email-шторка как `FlowSheet`.

## 11. Данные для макета
Гость; данных сида не требуется (форма без данных).

## Дельта D16 (2026-10-12, #7325)

DEC-223 D16-E1: главный способ входа — телефон, второй — ключ доступа, Google и e-mail свёрнуты в «Інші способи»; тот же вид у «Вітання» и шторки входа гостя на `/p`. Домен есть (OTP, passkey), меняется только порядок и компоновка.

## Дельта D32 (2026-10-13, #7523)

DEC-290: одни двери — SMS основной, «Отримати код у Telegram» запасной, шторка «Інші способи»; новый номер — только имя; выход без страницы. DEC-122 (channel order reversed by DEC-152) п.1–2 — Superseded in part.

## Дельта D33 (2026-10-13, #7535)

DEC-294: ожидание Telegram с таймером; вход и регистрация по e-mail — разные запросы в одной двери (вход не различает «нет почты» и «неверный пароль»); один экран «Перевірте пошту»; новый пароль с правилами Identity (≥ 10, цифра, заглавная, строчная, символ) и выходом на других устройствах. DEC-295: способы входа и «Вийти на всіх інших».

## Дельта D35 (2026-10-13, #7561)

DEC-307: экран приветствия W3-01 несёт вордмарку и слоган «Твої знання. Твої люди. Твоя Довіра.», строкой ниже — «Заняття, учні й простір — в одному місці».
