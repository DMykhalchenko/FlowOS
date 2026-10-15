# Триаж E0 — таблица привязок (15.10)

Trace ID: D44-R2 · E0-T · Эпик #7633 · задача #7641. Основание: D44 §7a (E0-T) и ответ владельца «Триаж E0 — что удаляем сейчас» (15.10).

В E0 удаляется только мёртвое (PR #7751 — CSS, #7750 — resx). Всё остальное привязано к этапу P и уходит в PR переписи страницы. Этап P конкретной страницы — по [D44 §4](decisions-D44-delivery-process.md#4-порядок-работ-и-энейблеры); здесь привязка идёт к **компоненту/файлу**, а страница, которая его рендерит, определяет этап.

## 1. Гарды, читающие разметку (74, strict)

Решение владельца: **в E0 гарды не удаляются.** Классификация — по перечисленным им правилам; всё остальное «?».

| Гард | Файл | Решение |
|---|---|---|
| `AssistRowDetailBudget` | `Web/AssistRowDetailBudgetGuardTests.cs` | **удалить в PR переписи страницы** (правило владельца §3: привязан к структуре старой страницы) |
| `AuthCaptionKeyboard` | `Web/AuthCaptionKeyboardGuardTests.cs` | **?** — не подпадает под перечисленные правила; разберёт владелец |
| `AuthMethodChooser` | `Web/AuthMethodChooserGuardTests.cs` | **?** — не подпадает под перечисленные правила; разберёт владелец |
| `AuthProviderIconSize` | `Web/AuthProviderIconSizeGuardTests.cs` | **?** — не подпадает под перечисленные правила; разберёт владелец |
| `BookingPicker` | `Web/BookingPickerGuardTests.cs` | **удалить в PR переписи страницы** (правило владельца §3: привязан к структуре старой страницы) |
| `CanonInputSize` | `Web/CanonInputSizeGuardTests.cs` | **оставить**, адаптировать к новой разметке при переписи (правило владельца §3) |
| `CanonNoFill` | `Web/CanonNoFillGuardTests.cs` | **оставить**, адаптировать к новой разметке при переписи (правило владельца §3) |
| `CanonNoIsMobile` | `Web/CanonNoIsMobileGuardTests.cs` | **оставить**, адаптировать к новой разметке при переписи (правило владельца §3) |
| `CanonStatusNoPill` | `Web/CanonStatusNoPillGuardTests.cs` | **оставить**, адаптировать к новой разметке при переписи (правило владельца §3) |
| `CheckoutRefusal` | `Web/CheckoutRefusalGuardTests.cs` | **удалить в PR переписи страницы** (правило владельца §3: привязан к структуре старой страницы) |
| `CookieConsentWiring` | `Web/CookieConsentWiringGuardTests.cs` | **?** — не подпадает под перечисленные правила; разберёт владелец |
| `CreateSlotPriceLabelInset` | `Web/CreateSlotPriceLabelInsetGuardTests.cs` | **удалить в PR переписи страницы** (правило владельца §3: привязан к структуре старой страницы) |
| `CrestSingleSource` | `Web/CrestSingleSourceGuardTests.cs` | **?** — не подпадает под перечисленные правила; разберёт владелец |
| `DeadComponent` | `Web/DeadComponentGuardTests.cs` | **?** — не подпадает под перечисленные правила; разберёт владелец |
| `DesignRuleRatchet` | `Web/DesignRuleRatchetGuardTests.cs` | **оставить**, адаптировать к новой разметке при переписи (правило владельца §3) |
| `DesignTokenDocFidelity` | `Web/DesignTokenDocFidelityGuardTests.cs` | **оставить**, адаптировать к новой разметке при переписи (правило владельца §3) |
| `DetailPaneClearSelection` | `Web/DetailPaneClearSelectionGuardTests.cs` | **?** — не подпадает под перечисленные правила; разберёт владелец |
| `DetailSheetExitKey` | `Web/DetailSheetExitKeyGuardTests.cs` | **?** — не подпадает под перечисленные правила; разберёт владелец |
| `DisciplineMultiSelectPanelWidth` | `Web/DisciplineMultiSelectPanelWidthGuardTests.cs` | **удалить в PR переписи страницы** (правило владельца §3: привязан к структуре старой страницы) |
| `DockBottomReserve` | `Web/DockBottomReserveGuardTests.cs` | **оставить**, адаптировать к новой разметке при переписи (правило владельца §3) |
| `DockDangerKeyRatchet` | `Web/DockDangerKeyRatchetGuardTests.cs` | **оставить**, адаптировать к новой разметке при переписи (правило владельца §3) |
| `DockKeyIcon` | `Web/DockKeyIconGuardTests.cs` | **оставить**, адаптировать к новой разметке при переписи (правило владельца §3) |
| `DockKeyLocalization` | `Web/DockKeyLocalizationGuardTests.cs` | **оставить**, адаптировать к новой разметке при переписи (правило владельца §3) |
| `DockLifetime` | `Web/DockLifetimeGuardTests.cs` | **оставить**, адаптировать к новой разметке при переписи (правило владельца §3) |
| `DockScrollPadding` | `Web/DockScrollPaddingGuardTests.cs` | **оставить**, адаптировать к новой разметке при переписи (правило владельца §3) |
| `DomainRejection` | `Web/DomainRejectionGuardTests.cs` | **?** — не подпадает под перечисленные правила; разберёт владелец |
| `ExternalCssImport` | `Web/ExternalCssImportGuardTests.cs` | **?** — не подпадает под перечисленные правила; разберёт владелец |
| `FeedAssistRouting` | `Web/FeedAssistRoutingGuardTests.cs` | **?** — не подпадает под перечисленные правила; разберёт владелец |
| `FeedHost` | `Web/FeedHostGuardTests.cs` | **?** — не подпадает под перечисленные правила; разберёт владелец |
| `FeedTerminus` | `Web/FeedTerminusGuardTests.cs` | **?** — не подпадает под перечисленные правила; разберёт владелец |
| `FlowButtonSecondaryStyled` | `Web/FlowButtonSecondaryStyledGuardTests.cs` | **?** — не подпадает под перечисленные правила; разберёт владелец |
| `FlowCardSizing` | `Web/FlowCardSizingGuardTests.cs` | **?** — не подпадает под перечисленные правила; разберёт владелец |
| `FlowDataGridStyle` | `Web/FlowDataGridStyleGuardTests.cs` | **?** — не подпадает под перечисленные правила; разберёт владелец |
| `FlowDataGridStyling` | `Web/FlowDataGridStylingGuardTests.cs` | **?** — не подпадает под перечисленные правила; разберёт владелец |
| `FlowInputTypeParameter` | `Web/FlowInputTypeParameterGuardTests.cs` | **?** — не подпадает под перечисленные правила; разберёт владелец |
| `FlowSegmentedTouchTarget` | `Web/FlowSegmentedTouchTargetGuardTests.cs` | **?** — не подпадает под перечисленные правила; разберёт владелец |
| `FoldedRouteDeclaration` | `Web/FoldedRouteDeclarationGuardTests.cs` | **?** — не подпадает под перечисленные правила; разберёт владелец |
| `FullWidthButton` | `Web/FullWidthButtonGuardTests.cs` | **?** — не подпадает под перечисленные правила; разберёт владелец |
| `GtmTagLayer` | `Web/GtmTagLayerGuardTests.cs` | **оставить**, адаптировать к новой разметке при переписи (правило владельца §3) |
| `Hover` | `Web/HoverGuardTests.cs` | **оставить**, адаптировать к новой разметке при переписи (правило владельца §3) |
| `InkContrast` | `Web/InkContrastGuardTests.cs` | **оставить**, адаптировать к новой разметке при переписи (правило владельца §3) |
| `InlineStyleCsp` | `Web/InlineStyleCspGuardTests.cs` | **оставить**, адаптировать к новой разметке при переписи (правило владельца §3) |
| `IosRotationShell` | `Web/IosRotationShellGuardTests.cs` | **?** — не подпадает под перечисленные правила; разберёт владелец |
| `LogoutControlPresence` | `Web/LogoutControlPresenceGuardTests.cs` | **?** — не подпадает под перечисленные правила; разберёт владелец |
| `MasterDetailFadeBuffer` | `Web/MasterDetailFadeBufferGuardTests.cs` | **?** — не подпадает под перечисленные правила; разберёт владелец |
| `NativeControlChrome` | `Web/NativeControlChromeGuardTests.cs` | **?** — не подпадает под перечисленные правила; разберёт владелец |
| `NavDockThreeKeys` | `Web/NavDockThreeKeysGuardTests.cs` | **оставить**, адаптировать к новой разметке при переписи (правило владельца §3) |
| `NavTargetsResolveToPages` | `Web/NavTargetsResolveToPagesGuardTests.cs` | **?** — не подпадает под перечисленные правила; разберёт владелец |
| `NoKanjiInUi` | `Web/NoKanjiInUiGuardTests.cs` | **оставить**, адаптировать к новой разметке при переписи (правило владельца §3) |
| `NoindexMeta` | `Web/NoindexMetaGuardTests.cs` | **оставить**, адаптировать к новой разметке при переписи (правило владельца §3) |
| `OrderPicker` | `Web/OrderPickerGuardTests.cs` | **удалить в PR переписи страницы** (правило владельца §3: привязан к структуре старой страницы) |
| `PageRouteEndpointCollision` | `Web/PageRouteEndpointCollisionGuardTests.cs` | **?** — не подпадает под перечисленные правила; разберёт владелец |
| `PageSpecRoute` | `Web/PageSpecRouteGuardTests.cs` | **?** — не подпадает под перечисленные правила; разберёт владелец |
| `PermissionCheck` | `Web/PermissionCheckGuardTests.cs` | **?** — не подпадает под перечисленные правила; разберёт владелец |
| `PublicChromeOwnership` | `Web/PublicChromeOwnershipGuardTests.cs` | **?** — не подпадает под перечисленные правила; разберёт владелец |
| `PublicFunnelLandingLayout` | `Web/PublicFunnelLandingLayoutGuardTests.cs` | **?** — не подпадает под перечисленные правила; разберёт владелец |
| `PublicPageSweep` | `Web/PublicPageSweep.cs` | **?** — не подпадает под перечисленные правила; разберёт владелец |
| `RadzenInteropScript` | `Web/RadzenInteropScriptGuardTests.cs` | **?** — не подпадает под перечисленные правила; разберёт владелец |
| `RazorStringParameterLiteral` | `Web/RazorStringParameterLiteralGuardTests.cs` | **?** — не подпадает под перечисленные правила; разберёт владелец |
| `ReconnectModalShipsNoText` | `Web/ReconnectModalShipsNoTextGuardTests.cs` | **?** — не подпадает под перечисленные правила; разберёт владелец |
| `ScopedCssBorrow` | `Web/ScopedCssBorrowGuardTests.cs` | **?** — не подпадает под перечисленные правила; разберёт владелец |
| `ScreenshotShootersDisableCache` | `Web/ScreenshotShootersDisableCacheGuardTests.cs` | **?** — не подпадает под перечисленные правила; разберёт владелец |
| `ScrollAxisSilence` | `Web/ScrollAxisSilenceGuardTests.cs` | **?** — не подпадает под перечисленные правила; разберёт владелец |
| `ServerFailureLogging` | `Web/ServerFailureLoggingGuardTests.cs` | **?** — не подпадает под перечисленные правила; разберёт владелец |
| `SheetCloseContract` | `Web/SheetCloseContractGuardTests.cs` | **?** — не подпадает под перечисленные правила; разберёт владелец |
| `SitemapCoverage` | `Web/SitemapCoverageGuardTests.cs` | **оставить**, адаптировать к новой разметке при переписи (правило владельца §3) |
| `SitemapDocCoverage` | `Web/SitemapDocCoverageGuardTests.cs` | **оставить**, адаптировать к новой разметке при переписи (правило владельца §3) |
| `SystemPageTouchTarget` | `Web/SystemPageTouchTargetGuardTests.cs` | **?** — не подпадает под перечисленные правила; разберёт владелец |
| `ThemeSingleCarrier` | `Web/ThemeSingleCarrierGuardTests.cs` | **оставить**, адаптировать к новой разметке при переписи (правило владельца §3) |
| `TokenAllowlist` | `Web/TokenAllowlistGuardTests.cs` | **оставить**, адаптировать к новой разметке при переписи (правило владельца §3) |
| `UploadControl` | `Web/UploadControlGuardTests.cs` | **?** — не подпадает под перечисленные правила; разберёт владелец |
| `UserVisibleLiteral` | `Web/UserVisibleLiteralGuardTests.cs` | **оставить**, адаптировать к новой разметке при переписи (правило владельца §3) |
| `WashiFormLayout` | `Web/WashiFormLayoutGuardTests.cs` | **удалить в PR переписи страницы** (правило владельца §3: привязан к структуре старой страницы) |
| `WebClientScopeIsolation` | `Web/WebClientScopeIsolationGuardTests.cs` | **?** — не подпадает под перечисленные правила; разберёт владелец |

Итого: оставить — 24, удалить с страницей — 7, «?» — 43. Две строки против версии 14.10: файлов гардов стало 99, одна из новых — `DockDangerKeyRatchetGuardTests` (оставить); какая вторая — не сверял.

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
