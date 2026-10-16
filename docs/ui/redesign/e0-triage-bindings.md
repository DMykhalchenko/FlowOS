# Триаж E0 — таблица привязок (15.10)

Trace ID: D44-R2 · E0-T · Эпик #7633 · задача #7641. Основание: D44 §7a (E0-T) и ответ владельца «Триаж E0 — что удаляем сейчас» (15.10).

В E0 удаляется только мёртвое (PR #7751 — CSS, #7750 — resx). Всё остальное привязано к этапу P и уходит в PR переписи страницы. Этап P конкретной страницы — по [D44 §4](decisions-D44-delivery-process.md#4-порядок-работ-и-энейблеры); здесь привязка идёт к **компоненту/файлу**, а страница, которая его рендерит, определяет этап.

## Решение владельца (15.10, «15e §3»; текст получен в чате 16.10)

**Оставить и переписать** под новую разметку (роль, текст, `data-testid`, токены), если гард защищает **поведение или правило канона**. **Удалить вместе со страницей**, если он проверяет **структуру старой страницы**: имена классов, вложенность DOM, пиксельные ширины конкретного старого макета. При сомнении — оставить и переписать. Удаление допустимо только тогда, когда этого поведения нет на доске и в D-документе.

Классификация по именам (отчёт 15.10). Если содержание гарда ей противоречит, побеждает содержание: строка поправлена и это сказано в её примечании.

| Решение | Гарды | Этап |
|---|---|---|
| **Оставить** (правило; адаптировать при переписи) | 53 гарда, поимённо в таблице ниже, включая `TelegramMiniAppWebHandoff` («wide») | — |
| **Переписать с компонентом** | `FlowCardSizing`, `FlowButtonSecondaryStyled`, `DetailPaneClearSelection`, `DetailSheetExitKey`, `MasterDetailFadeBuffer`, `WashiFormLayout` (проверяет глобальные `.flow-form`, `.flow-field-label-text`, `.flow-button-*` — с FlowButton и формами); `FlowDataGridStyle` + `FlowDataGridStyling` — слить в один | E2–E3 |
| **Удалить вместе с Radzen** (D47, свои пикеры) | `RadzenInteropScript` | с PR удаления Radzen |
| **Переписать со страницей входа** | `AuthCaptionKeyboard`, `AuthMethodChooser`, `AuthProviderIconSize` | P5 (двері входу) |
| **Удалить/переписать со страницей** (структура старой страницы) | `BookingPicker` (P1); `FeedHost`, `FeedTerminus`, `FeedAssistRouting`, `AssistRowDetailBudget` (P1, лента учня; хостовая часть — P2); `OrderPicker` (P2, магазин простору); `CreateSlotPriceLabelInset`, `DisciplineMultiSelectPanelWidth` (P3, візард); `PublicFunnelLandingLayout` (P4) | P1–P4 |

`CheckoutRefusal` проверяет поведение (каждый вызов оплаты обрабатывает отказ, #3408) — **оставить, переписать в P1** под новую оплату. Он входит в «оставить» ниже.

## Плашка ошибки отправки (D45, #7651)

Отдельной задачи подключения `FlowGeneralError` к остальным формам нет: временных правок старых форм не делаем (D44-R3). Плашка подключается в PR переписи каждой страницы (P1–P5), и в DoD такой страницы есть строка: **«форма использует общую плашку ошибки D45 (#7651)»**. Сейчас единственный вызов — `CreateHallPage`.

## 1. Гарды, читающие разметку (75, strict)

Решение владельца: **в E0 гарды не удаляются.** Классификация — по решению владельца 15.10, раздел ниже (строк «?» нет, #7822; первая версия таблицы, #7811 / #7812, применяла то же правило по пересказу и местами расходилась).

| Гард | Файл | Решение |
|---|---|---|
| `AssistRowDetailBudget` | `Web/AssistRowDetailBudgetGuardTests.cs` | **удалить/переписать со страницей** (P1, лента учня; хостовая часть — P2) — бюджет детали строки старой ленты |
| `AuthCaptionKeyboard` | `Web/AuthCaptionKeyboardGuardTests.cs` | **переписать со страницей входа** (P5, двері входу) — подпись согласия в потоке (DEC-158) — поведение остаётся, разметка `SignInPage` переписывается |
| `AuthMethodChooser` | `Web/AuthMethodChooserGuardTests.cs` | **переписать со страницей входа** (P5, двері входу) — разметка `SignInPage` («Продовжити з …») |
| `AuthProviderIconSize` | `Web/AuthProviderIconSizeGuardTests.cs` | **переписать со страницей входа** (P5, двері входу) — правило из `SignInPage.razor.css` |
| `BookingPicker` | `Web/BookingPickerGuardTests.cs` | **удалить/переписать со страницей** (P1) — структура старого выбора слота |
| `CanonInputSize` | `Web/CanonInputSizeGuardTests.cs` | **оставить**, адаптировать при переписи (решение владельца 15.10: защищает правило/поведение) —  |
| `CanonNoFill` | `Web/CanonNoFillGuardTests.cs` | **оставить**, адаптировать при переписи (решение владельца 15.10: защищает правило/поведение) —  |
| `CanonNoIsMobile` | `Web/CanonNoIsMobileGuardTests.cs` | **оставить**, адаптировать при переписи (решение владельца 15.10: защищает правило/поведение) —  |
| `CanonStatusNoPill` | `Web/CanonStatusNoPillGuardTests.cs` | **оставить**, адаптировать при переписи (решение владельца 15.10: защищает правило/поведение) —  |
| `CheckoutRefusal` | `Web/CheckoutRefusalGuardTests.cs` | **оставить**, переписать в P1 под новую оплату — проверяет поведение: каждый вызов оплаты обрабатывает отказ (#3408) — решение владельца 15.10 |
| `CookieConsentWiring` | `Web/CookieConsentWiringGuardTests.cs` | **оставить**, адаптировать при переписи (решение владельца 15.10: защищает правило/поведение) — поведение |
| `CreateSlotPriceLabelInset` | `Web/CreateSlotPriceLabelInsetGuardTests.cs` | **удалить/переписать со страницей** (P3, візард) — отступ метки цены старой формы |
| `CrestSingleSource` | `Web/CrestSingleSourceGuardTests.cs` | **оставить**, адаптировать при переписи (решение владельца 15.10: защищает правило/поведение) — правило канона |
| `DeadComponent` | `Web/DeadComponentGuardTests.cs` | **оставить**, адаптировать при переписи (решение владельца 15.10: защищает правило/поведение) — мёртвый код; правило |
| `DesignRuleRatchet` | `Web/DesignRuleRatchetGuardTests.cs` | **оставить**, адаптировать при переписи (решение владельца 15.10: защищает правило/поведение) —  |
| `DesignTokenDocFidelity` | `Web/DesignTokenDocFidelityGuardTests.cs` | **оставить**, адаптировать при переписи (решение владельца 15.10: защищает правило/поведение) —  |
| `DetailPaneClearSelection` | `Web/DetailPaneClearSelectionGuardTests.cs` | **переписать с компонентом** (E2–E3, когда компонент меняется) — поведение «Назад закрывает всё» сохраняется; список полей `FeedPage` переписывается с компонентом |
| `DetailSheetExitKey` | `Web/DetailSheetExitKeyGuardTests.cs` | **переписать с компонентом** (E2–E3, когда компонент меняется) — выход из шторки — правило канона §6b; сверить с `SheetCloseContract` и D41-F6 при переписи |
| `DisciplineMultiSelectPanelWidth` | `Web/DisciplineMultiSelectPanelWidthGuardTests.cs` | **удалить/переписать со страницей** (P3, візард) — пиксельная ширина панели старого макета |
| `DockBottomReserve` | `Web/DockBottomReserveGuardTests.cs` | **оставить**, адаптировать при переписи (решение владельца 15.10: защищает правило/поведение) —  |
| `DockDangerKeyRatchet` | `Web/DockDangerKeyRatchetGuardTests.cs` | **оставить**, адаптировать при переписи (решение владельца 15.10: защищает правило/поведение) —  |
| `DockKeyIcon` | `Web/DockKeyIconGuardTests.cs` | **оставить**, адаптировать при переписи (решение владельца 15.10: защищает правило/поведение) —  |
| `DockKeyLocalization` | `Web/DockKeyLocalizationGuardTests.cs` | **оставить**, адаптировать при переписи (решение владельца 15.10: защищает правило/поведение) —  |
| `DockLifetime` | `Web/DockLifetimeGuardTests.cs` | **оставить**, адаптировать при переписи (решение владельца 15.10: защищает правило/поведение) —  |
| `DockScrollPadding` | `Web/DockScrollPaddingGuardTests.cs` | **оставить**, адаптировать при переписи (решение владельца 15.10: защищает правило/поведение) —  |
| `DomainRejection` | `Web/DomainRejectionGuardTests.cs` | **оставить**, адаптировать при переписи (решение владельца 15.10: защищает правило/поведение) — поведение |
| `ExternalCssImport` | `Web/ExternalCssImportGuardTests.cs` | **оставить**, адаптировать при переписи (решение владельца 15.10: защищает правило/поведение) — правило |
| `FeedAssistRouting` | `Web/FeedAssistRoutingGuardTests.cs` | **удалить/переписать со страницей** (P1, лента учня; хостовая часть — P2) — содержание: ассисты только через `IFeedAssistProvider` (§6a) и регрессия #2326 «обманчивый тупик» — правило переписывается в P1 (review #7812) |
| `FeedHost` | `Web/FeedHostGuardTests.cs` | **удалить/переписать со страницей** (P1, лента учня; хостовая часть — P2) — содержание: осиротевший `FlowFeed<T>` не возвращается (как `DeadComponent`) — эта проверка переезжает в новый тест P1, структурная часть барабан-хоста удаляется (review #7812) |
| `FeedTerminus` | `Web/FeedTerminusGuardTests.cs` | **удалить/переписать со страницей** (P1, лента учня; хостовая часть — P2) — содержание: конечная лента, «в календар» последний элемент (§6a, #1955) — правило переписывается в P1, структурная часть удаляется (review #7812) |
| `FlowButtonSecondaryStyled` | `Web/FlowButtonSecondaryStyledGuardTests.cs` | **переписать с компонентом** (E2–E3, когда компонент меняется) — стиль варианта Secondary; заменяется проверкой нового FlowButton |
| `FlowCardSizing` | `Web/FlowCardSizingGuardTests.cs` | **переписать с компонентом** (E2–E3, когда компонент меняется) — размеры строки FlowCard по закону «камертона»; уходит с переписью строки |
| `FlowDataGridStyle` | `Web/FlowDataGridStyleGuardTests.cs` | **переписать с компонентом** (E2–E3, когда компонент меняется) — **слить с `FlowDataGridStyling` в один** гард; селекторы под Radzen, остаются до D47 |
| `FlowDataGridStyling` | `Web/FlowDataGridStylingGuardTests.cs` | **переписать с компонентом** (E2–E3, когда компонент меняется) — **слить с `FlowDataGridStyle` в один** гард (дубль #816); остаётся до D47 |
| `FlowInputTypeParameter` | `Web/FlowInputTypeParameterGuardTests.cs` | **оставить**, адаптировать при переписи (решение владельца 15.10: защищает правило/поведение) — контракт; переносится на новый компонент поля (#7649) |
| `FlowSegmentedTouchTarget` | `Web/FlowSegmentedTouchTargetGuardTests.cs` | **оставить**, адаптировать при переписи (решение владельца 15.10: защищает правило/поведение) — правило |
| `FoldedRouteDeclaration` | `Web/FoldedRouteDeclarationGuardTests.cs` | **оставить**, адаптировать при переписи (решение владельца 15.10: защищает правило/поведение) — не разметка |
| `FullWidthButton` | `Web/FullWidthButtonGuardTests.cs` | **оставить**, адаптировать при переписи (решение владельца 15.10: защищает правило/поведение) — храповик канона §3/§4 |
| `GtmTagLayer` | `Web/GtmTagLayerGuardTests.cs` | **оставить**, адаптировать при переписи (решение владельца 15.10: защищает правило/поведение) —  |
| `Hover` | `Web/HoverGuardTests.cs` | **оставить**, адаптировать при переписи (решение владельца 15.10: защищает правило/поведение) —  |
| `InkContrast` | `Web/InkContrastGuardTests.cs` | **оставить**, адаптировать при переписи (решение владельца 15.10: защищает правило/поведение) —  |
| `InlineStyleCsp` | `Web/InlineStyleCspGuardTests.cs` | **оставить**, адаптировать при переписи (решение владельца 15.10: защищает правило/поведение) —  |
| `IosRotationShell` | `Web/IosRotationShellGuardTests.cs` | **оставить**, адаптировать при переписи (решение владельца 15.10: защищает правило/поведение) — поведение оболочки |
| `LogoutControlPresence` | `Web/LogoutControlPresenceGuardTests.cs` | **оставить**, адаптировать при переписи (решение владельца 15.10: защищает правило/поведение) — поведение; место меняется с D46 §2a (#7655) |
| `MasterDetailFadeBuffer` | `Web/MasterDetailFadeBufferGuardTests.cs` | **переписать с компонентом** (E2–E3, когда компонент меняется) — затухание мастер-полосы `FlowMasterDetail`; уходит с переписью компонента |
| `NativeControlChrome` | `Web/NativeControlChromeGuardTests.cs` | **оставить**, адаптировать при переписи (решение владельца 15.10: защищает правило/поведение) — правило; остаётся после D47 |
| `NavDockThreeKeys` | `Web/NavDockThreeKeysGuardTests.cs` | **оставить**, адаптировать при переписи (решение владельца 15.10: защищает правило/поведение) —  |
| `NavTargetsResolveToPages` | `Web/NavTargetsResolveToPagesGuardTests.cs` | **оставить**, адаптировать при переписи (решение владельца 15.10: защищает правило/поведение) — поведение |
| `NoKanjiInUi` | `Web/NoKanjiInUiGuardTests.cs` | **оставить**, адаптировать при переписи (решение владельца 15.10: защищает правило/поведение) —  |
| `NoindexMeta` | `Web/NoindexMetaGuardTests.cs` | **оставить**, адаптировать при переписи (решение владельца 15.10: защищает правило/поведение) —  |
| `OrderPicker` | `Web/OrderPickerGuardTests.cs` | **удалить/переписать со страницей** (P2, магазин простору) — структура старого выбора заказа |
| `PageRouteEndpointCollision` | `Web/PageRouteEndpointCollisionGuardTests.cs` | **оставить**, адаптировать при переписи (решение владельца 15.10: защищает правило/поведение) — поведение |
| `PageSpecRoute` | `Web/PageSpecRouteGuardTests.cs` | **оставить**, адаптировать при переписи (решение владельца 15.10: защищает правило/поведение) — честность документов |
| `PermissionCheck` | `Web/PermissionCheckGuardTests.cs` | **оставить**, адаптировать при переписи (решение владельца 15.10: защищает правило/поведение) — правило |
| `PublicChromeOwnership` | `Web/PublicChromeOwnershipGuardTests.cs` | **оставить**, адаптировать при переписи (решение владельца 15.10: защищает правило/поведение) — правило page-canon §8 |
| `PublicFunnelLandingLayout` | `Web/PublicFunnelLandingLayoutGuardTests.cs` | **удалить/переписать со страницей** (P4) — публичная воронка на `LandingLayout`; сверить с D51 при переписи, правило «воронка не на `MainLayout`» не теряется |
| `PublicPageSweep` | `Web/PublicPageSweep.cs` | **оставить**, адаптировать при переписи (решение владельца 15.10: защищает правило/поведение) — не гард, а общий инструмент двух гардов; остаётся пока они остаются |
| `RadzenInteropScript` | `Web/RadzenInteropScriptGuardTests.cs` | **удалить вместе с Radzen** (D47, свои пикеры) — с PR удаления Radzen; скрипт интеропа Radzen |
| `RazorStringParameterLiteral` | `Web/RazorStringParameterLiteralGuardTests.cs` | **оставить**, адаптировать при переписи (решение владельца 15.10: защищает правило/поведение) — ловушка Razor |
| `ReconnectModalShipsNoText` | `Web/ReconnectModalShipsNoTextGuardTests.cs` | **оставить**, адаптировать при переписи (решение владельца 15.10: защищает правило/поведение) — поведение |
| `ScopedCssBorrow` | `Web/ScopedCssBorrowGuardTests.cs` | **оставить**, адаптировать при переписи (решение владельца 15.10: защищает правило/поведение) — правило; нужно переписи |
| `ScreenshotShootersDisableCache` | `Web/ScreenshotShootersDisableCacheGuardTests.cs` | **оставить**, адаптировать при переписи (решение владельца 15.10: защищает правило/поведение) — правило инструмента |
| `ScrollAxisSilence` | `Web/ScrollAxisSilenceGuardTests.cs` | **оставить**, адаптировать при переписи (решение владельца 15.10: защищает правило/поведение) — правило |
| `ServerFailureLogging` | `Web/ServerFailureLoggingGuardTests.cs` | **оставить**, адаптировать при переписи (решение владельца 15.10: защищает правило/поведение) — поведение |
| `SheetCloseContract` | `Web/SheetCloseContractGuardTests.cs` | **оставить**, адаптировать при переписи (решение владельца 15.10: защищает правило/поведение) — правило канона §4d |
| `SitemapCoverage` | `Web/SitemapCoverageGuardTests.cs` | **оставить**, адаптировать при переписи (решение владельца 15.10: защищает правило/поведение) —  |
| `SitemapDocCoverage` | `Web/SitemapDocCoverageGuardTests.cs` | **оставить**, адаптировать при переписи (решение владельца 15.10: защищает правило/поведение) —  |
| `SystemPageTouchTarget` | `Web/SystemPageTouchTargetGuardTests.cs` | **оставить**, адаптировать при переписи (решение владельца 15.10: защищает правило/поведение) — правило; список страниц обновить при переписи |
| `ThemeSingleCarrier` | `Web/ThemeSingleCarrierGuardTests.cs` | **оставить**, адаптировать при переписи (решение владельца 15.10: защищает правило/поведение) —  |
| `TokenAllowlist` | `Web/TokenAllowlistGuardTests.cs` | **оставить**, адаптировать при переписи (решение владельца 15.10: защищает правило/поведение) —  |
| `UploadControl` | `Web/UploadControlGuardTests.cs` | **оставить**, адаптировать при переписи (решение владельца 15.10: защищает правило/поведение) — правило |
| `UserVisibleLiteral` | `Web/UserVisibleLiteralGuardTests.cs` | **оставить**, адаптировать при переписи (решение владельца 15.10: защищает правило/поведение) —  |
| `WashiFormLayout` | `Web/WashiFormLayoutGuardTests.cs` | **переписать с компонентом** (E2–E3, когда компонент меняется) — проверяет глобальные `.flow-form`, `.flow-field-label-text`, `.flow-button-*` — переписывается вместе с FlowButton и формами |
| `WebClientScopeIsolation` | `Web/WebClientScopeIsolationGuardTests.cs` | **оставить**, адаптировать при переписи (решение владельца 15.10: защищает правило/поведение) — ADR-0014 |
| `TelegramMiniAppWebHandoff` | `Web/TelegramMiniAppWebHandoffGuardTests.cs` | **оставить**, адаптировать при переписи (решение владельца 15.10: защищает правило/поведение) — решение владельца 15.10 («wide»); в таблице 14.10 не было, 75-й гард |

Итого (75 гардов): оставить — 54 (с `CheckoutRefusal`, переписать в P1), переписать с компонентом (E2–E3) — 8, удалить вместе с Radzen — 1, переписать со страницей входа (P5) — 3, удалить/переписать со страницей (P1–P4) — 9, «?» — 0. Таблица 14.10 не знала `TelegramMiniAppWebHandoff` (`Web/TelegramMiniAppWebHandoffGuardTests.cs`), он добавлен.

**Удалено в PR #7751 вместе с мёртвым CSS** (гарды, утверждавшие существование мёртвого правила — не в E0-таблице выше): `FlowCardSizing.FocusRow_BoostsAvatarAura`, `FlowCardSizing.Avatar_Size_DerivesFromAccent`, `FlowDataGridCssGuard.AdminPage_GridChildren_CanShrinkBelowContent`, строка `.flow-app-master` в `DockBottomReserve`.

## 2. CSS «вероятно» — не удаляется в E0 (113 scoped в 25 файлах)

Динамический префикс (`name-@x`, `name-{x}`) строит часть имён — в PR переписи страницы видно, какие модификаторы реально строятся. Этап — этап страницы, рендерящей компонент.

| Файл | Классов | Классы |
|---|---|---|
| `Components/Pages/Account/TenantUnavailablePage.razor.css` | 2 | `tu-icon-wrap--suspended`, `tu-icon-wrap--setup-incomplete` |
| `Components/Pages/Platform/Legal/LegalDocumentEditorPage.razor.css` | 3 | `le-pill-pub`, `le-pill-draft`, `le-pill-old` |
| `Components/Pages/Platform/Legal/LegalDocumentsPage.razor.css` | 3 | `lg-pill-pub`, `lg-pill-draft`, `lg-pill-old` |
| `Components/Pages/Practitioner/CollaborationsPage.razor.css` | 8 | `cl-status-pill--invited`, `cl-status-pill--active`, `cl-status-pill--paused`, `cl-status-pill--ended`, `cl-status-pill--declined`, `cl-status-pill--withdrawn`, `cl-message--success`, `cl-message--error` |
| `Components/Pages/Practitioner/FindSpacePage.razor.css` | 5 | `disc-tag--wood`, `disc-tag--fire`, `disc-tag--earth`, `disc-tag--metal`, `disc-tag--water` |
| `Components/Pages/Practitioner/RentChargesPage.razor.css` | 4 | `cl-status-pill--due`, `cl-status-pill--settled`, `cl-status-pill--waived`, `cl-status-pill--cancelled` |
| `Components/Pages/Public/PractitionerDirectoryPage.razor.css` | 5 | `pd-disc--wood`, `pd-disc--fire`, `pd-disc--earth`, `pd-disc--metal`, `pd-disc--water` |
| `Components/Shared/BookingDetail.razor.css` | 4 | `bkd-badge--ok`, `bkd-badge--wait`, `bkd-badge--term`, `bkd-badge--grey` |
| `Components/Shared/CalendarSourceMark.razor.css` | 1 | `csm--studio` |
| `Components/Shared/CrmClientDetail.razor.css` | 4 | `cc-activity-item--confirmed`, `cc-activity-item--cancelled`, `cc-badge--ok`, `cc-badge--term` |
| `Components/Shared/DisciplineMultiSelect.razor.css` | 10 | `dms-dot--wood`, `dms-dot--fire`, `dms-dot--earth`, `dms-dot--metal`, `dms-dot--water`, `dms-tag--wood`, `dms-tag--fire`, `dms-tag--earth`, `dms-tag--metal`, `dms-tag--water` |
| `Components/Shared/EnrollmentDetail.razor.css` | 3 | `end-badge--ok`, `end-badge--wait`, `end-badge--term` |
| `Components/Shared/EventDetail.razor.css` | 13 | `ev-state--ended`, `ev-state--live`, `ev-payment-label--paid`, `ev-payment-label--awaiting`, `ev-payment-label--membership`, `ev-payment-label--refunded`, `ev-transfer-result-row--moved`, `ev-transfer-result-row--already`, `ev-transfer-result-row--full`, `ev-transfer-result-row--failed`, `ev-roster-badge--present`, `ev-roster-badge--absent`, `ev-roster-badge--pending` |
| `Components/Shared/FlowCard.razor.css` | 8 | `fc-payment-label--paid`, `fc-payment-label--awaiting`, `fc-payment-label--membership`, `fc-payment-label--refunded`, `fc-depth-1`, `fc-depth-2`, `fc-depth-3`, `fc-depth-4` |
| `Components/Shared/FlowParticipants.razor.css` | 5 | `fp-av-wood`, `fp-av-fire`, `fp-av-earth`, `fp-av-metal`, `fp-av-water` |
| `Components/Shared/HostLeaseDetail.razor.css` | 3 | `hld-badge--ok`, `hld-badge--wait`, `hld-badge--term` |
| `Components/Shared/LearningPathDetail.razor.css` | 3 | `lpd-badge--ok`, `lpd-badge--wait`, `lpd-badge--term` |
| `Components/Shared/MembershipDetail.razor.css` | 2 | `mbd-badge--ok`, `mbd-badge--term` |
| `Components/Shared/OrderDetail.razor.css` | 3 | `ord-badge--ok`, `ord-badge--wait`, `ord-badge--term` |
| `Components/Shared/PaymentDetail.razor.css` | 3 | `pd-badge--ok`, `pd-badge--wait`, `pd-badge--term` |
| `Components/Shared/RentChargeDetail.razor.css` | 3 | `rc-badge--ok`, `rc-badge--wait`, `rc-badge--term` |
| `Components/Shared/SessionInterestDetail.razor.css` | 3 | `sid-badge--ok`, `sid-badge--wait`, `sid-badge--term` |
| `Components/Shared/Settings/SubscriptionSettingsBody.razor.css` | 6 | `sub-dot--ok`, `sub-dot--warn`, `sub-dot--muted`, `sub-dot--info`, `sub-status-meta--warn`, `sub-status-meta--info` |
| `Components/Shared/SlotDetail.razor.css` | 6 | `sld-badge--ok`, `sld-badge--wait`, `sld-badge--neutral`, `sld-badge--term`, `sld-badge--ended`, `sld-badge--grey` |
| `Components/Shared/WaitlistDetail.razor.css` | 3 | `wld-badge--ok`, `wld-badge--wait`, `wld-badge--term` |

### Global (`wwwroot/css`) — «вероятно» (16)

`flow-el-earth`, `flow-el-fire`, `flow-el-metal`, `flow-el-water`, `flow-el-wood`, `flow-status-badge-active`, `flow-status-badge-draft`, `flow-status-badge-failed`, `flow-status-badge-inactive`, `flow-status-badge-no-show`, `flow-status-badge-noshow`, `flow-status-badge-present`, `flow-status-badge-published`, `flow-status-badge-requested`, `flow-status-badge-scheduled`, `flow-status-badge-sent`

`flow-el-*` — пять стихий (токены EL): проверить, что `flow-el-@x` строится. `flow-status-badge-*` — `flow-status-badge-@x`.

**Исключены как фреймворковые (16):** `components-reconnect-failed`, `components-reconnect-failed-text`, `components-reconnect-rejected`, `components-reconnect-rejected-text`, `components-reconnect-resume-failed`, `components-reconnect-resume-failed-text`, `components-reconnect-show-text`, `rz-button`, `rz-button-primary`, `rz-data-grid`, `rz-datatable`, `rz-password`, `rz-sortable-column`, `rz-state-highlight`, `rz-textbox`, `validation-message`. Уходят вместе с фреймворком (Radzen — D47, свои пикеры), не раньше.

## 3. resx «вероятно» — не удаляется в E0

| Ресурс | Ключей | Из них «вероятно» | Крупнейшие префиксы |
|---|---|---|---|
| AdminResource | — | 362 | `Audit` ×56, `People` ×41, `Studios` ×37, `Users` ×37, `SubscriptionDetail` ×31 |
| PublicResource | — | 127 | `Settings` ×18, `ProfileSocial` ×12, `Disciplines` ×10, `Feed` ×9, `Achievement` ×8 |
| SharedResource | — | 165 | `Email` ×130, `Notifications` ×19, `Subscription` ×16 |
| StudioConditionsResource | — | 2 | `Conditions` ×2 |
| ValidationMessages | — | 15 | `FirstNameRequired` ×1, `LastNameRequired` ×1, `EmailRequired` ×1, `EmailInvalid` ×1, `TitleRequired` ×1 |

`ValidationMessages` (15) — не мёртвые: фреймворк находит по имени; исключены из счёта. `PublicResource.uk` на один ключ больше (`LearningPath.StepCount.Few`) — украинская форма множественного числа, не дефект.
