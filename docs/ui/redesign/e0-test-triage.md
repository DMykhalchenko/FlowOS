# Триаж bUnit-тестов (E0) — таблица привязок

Trace ID: D44-R4 · D44-R5 · DEC-346 item 4 · Эпик #7633 · задача #7643.

Основание: [D44-R4/R5](decisions-D44-delivery-process.md) (строки 36–37, 103–106), DEC-346 item 4, и уточнение E0-T (§7a, строка 106): **в E0 тесты не удаляются** — кроме мёртвых (проверяющих уже удалённый код). Каждая строка «удалить/переписать» привязана к этапу **P1–P5** страницы, которую тест покрывает, и исполняется **в PR переписи этой страницы** (R3/R4). Задача закрывается этой таблицей, а не удалением.

## Правило (D44-R4)

- Тест **класса/структуры** (селектор по CSS-классу старой разметки) → удаляется вместе со старой разметкой, **в PR переписи страницы**.
- Тест **поведения** («нажали → вызвана команда», состояние, видимый текст) → **переписывается** на роль / текст / `data-testid` (R5).
- **Сценарные** (запись, оплата, вход) → **адаптируются** (селекторы по ролям/именам), переживают редизайн — ловят регрессии поведения. **DoD: их поведенческие проверки обязаны выжить.**
- **Доменные и прикладные** тесты — **не трогаем** (поведение не меняется).

## Метод (измерено, не на глаз)

Per-file подсчёт на живом дереве: `[Fact]/[Theory]`; селекторы `.Find(All)("…[.#]…")` (class-coupled); стабильные (`[name=]`/`[action=]`/`data-testid`/`role=`/`GetByRole`/`*Label`); `cut.Markup`-ассерты (строковое совпадение по разметке/тексту); рендерит ли компонент. Категория — по правилу выше. **TSV измерения — источник истины за таблицей.**

## Дрейф против DEC-346

DEC-346 измеряла ветку D43: **265 файлов / 4906 тестов**. Живое `main` сейчас: **520 файлов с тестами / 5050 тестов** (tests/Component). Триаж — по живому дереву; число выросло, правило то же.

## Сводка

| Категория | Файлов | Тестов | Решение |
|---|---|---|---|
| структура (class-coupled) | 248 | 3190 | удалить/переписать в PR переписи страницы |
| поведение | 17 | 203 | переписать на роль/текст/`data-testid` |
| сценарные (запись/оплата/вход) | 30 | 431 | **адаптировать, выжить** (пересечение с двумя строками выше) |
| домен/приложение | 228 | 1595 | **не трогать** |
| гарды (#7811) | 27 | 62 | вне этой задачи |
| **итого** | **520** | **5050** | |

**E2E (`tests/UI`):** 28 `[SkippableFact]` (54 async-метода с хелперами), **0 role-локаторов**, 24 CSS `Locator()`, вне гейтов. Адаптируется так же (R5) в PR страниц; не удаляется.

## Сценарные файлы — обязаны выжить (DoD item 2)

Запись/оплата/вход: их поведенческие проверки переписываются на роль/текст/`data-testid` в PR страницы, НЕ удаляются.

| Файл | Тестов | class | stable | markup |
|---|---|---|---|---|
| `BookingPageTests.cs` | 69 | 146 | 33 | 26 |
| `PaymentDetailTests.cs` | 39 | 57 | 0 | 6 |
| `BookingWidgetPageTests.cs` | 35 | 98 | 20 | 22 |
| `FeedPagePaymentsTests.cs` | 34 | 80 | 12 | 18 |
| `PaymentsSettingsBodyTests.cs` | 32 | 48 | 16 | 17 |
| `CheckoutPageTests.cs` | 27 | 19 | 27 | 6 |
| `SpaceBookingSettingsBodyTests.cs` | 22 | 12 | 6 | 6 |
| `BookingWidgetSettingsTests.cs` | 19 | 47 | 8 | 1 |
| `BookingDetailTests.cs` | 18 | 14 | 6 | 4 |
| `BookingSettingsBodyTests.cs` | 17 | 13 | 13 | 6 |
| `LegalDocumentAuthoringPageTests.cs` | 15 | 20 | 0 | 32 |
| `VenuelessBookingPageTests.cs` | 13 | 28 | 0 | 4 |
| `FeedPageBookingsCreateKeyTests.cs` | 10 | 19 | 0 | 0 |
| `SignInErrorBannerTests.cs` | 9 | 9 | 3 | 2 |
| `AuthProviderButtonsTests.cs` | 8 | 14 | 4 | 6 |
| `PaymentFigureRowTests.cs` | 8 | 6 | 0 | 0 |
| `SignInBookingContextTests.cs` | 8 | 9 | 1 | 0 |
| `RegisterFormStateTests.cs` | 7 | 7 | 9 | 0 |
| `AuthFunnelLangThemeTests.cs` | 7 | 2 | 1 | 0 |
| `SignInDoorChannelsTests.cs` | 6 | 9 | 0 | 1 |
| `StoredPaymentMethodsBodyTests.cs` | 5 | 22 | 0 | 1 |
| `SignInPhoneHeldRefusalOpensEmailSheetTests.cs` | 4 | 5 | 2 | 0 |
| `SignInIntentLineTests.cs` | 4 | 5 | 0 | 1 |
| `CreateBookingPageTests.cs` | 4 | 0 | 0 | 3 |
| `AuthConsentFooterLinksTests.cs` | 3 | 3 | 0 | 0 |
| `RedirectToSignInTests.cs` | 2 | 0 | 0 | 0 |
| `AuthFunnelInFlowKeyTests.cs` | 2 | 4 | 1 | 0 |
| `FlowCardGuestInstructorTests.cs` | 2 | 2 | 0 | 0 |
| `PaymentsPageTests.cs` | 1 | 0 | 0 | 0 |
| `StudentPaymentsCategoryReachableTests.cs` | 1 | 1 | 0 | 0 |

## Структурные — удалить/переписать в PR переписи страницы (248)

| Файл | Тестов | class | stable | markup | сценарный |
|---|---|---|---|---|---|
| `EventDetailPageTests.cs` | 184 | 223 | 41 | 117 |  |
| `CreateSlotPageTests.cs` | 119 | 61 | 51 | 57 |  |
| `NotificationsSettingsBodyTests.cs` | 93 | 82 | 0 | 65 |  |
| `StudioClassesPageTests.cs` | 85 | 248 | 4 | 15 |  |
| `FlowCalendarTests.cs` | 79 | 260 | 4 | 2 |  |
| `PractitionerDirectoryPageTests.cs` | 74 | 163 | 6 | 3 |  |
| `BookingPageTests.cs` | 69 | 146 | 33 | 26 | да |
| `FlowCardTests.cs` | 56 | 91 | 8 | 10 |  |
| `StudioSettingsPageTests.cs` | 53 | 59 | 49 | 47 |  |
| `StudioPublicHomePageTests.cs` | 50 | 75 | 1 | 13 |  |
| `StudiosPagesTests.cs` | 43 | 85 | 8 | 61 |  |
| `FeedPageTests.cs` | 43 | 84 | 0 | 49 |  |
| `CreateVenuelessEventPageTests.cs` | 41 | 44 | 44 | 5 |  |
| `PeopleSettingsBodyTests.cs` | 39 | 79 | 9 | 0 |  |
| `PaymentDetailTests.cs` | 39 | 57 | 0 | 6 | да |
| `SecuritySettingsBodyTests.cs` | 38 | 53 | 30 | 6 |  |
| `HostLeaseDetailTests.cs` | 38 | 30 | 0 | 5 |  |
| `BookingWidgetPageTests.cs` | 35 | 98 | 20 | 22 | да |
| `CrmClientDetailTests.cs` | 34 | 52 | 1 | 13 |  |
| `FeedPagePaymentsTests.cs` | 34 | 80 | 12 | 18 | да |
| `PaymentsSettingsBodyTests.cs` | 32 | 48 | 16 | 17 | да |
| `UsersPageTests.cs` | 32 | 99 | 0 | 20 |  |
| `MembershipPurchasePageTests.cs` | 30 | 69 | 1 | 5 |  |
| `PractitionerPublicProfileAuraTests.cs` | 28 | 48 | 7 | 0 |  |
| `SubscriptionLedgerPageTests.cs` | 27 | 47 | 0 | 68 |  |
| `SubscriptionDetailPageTests.cs` | 27 | 25 | 0 | 46 |  |
| `PricingPageTests.cs` | 26 | 34 | 1 | 14 |  |
| `SubscriptionSettingsBodyTests.cs` | 26 | 17 | 2 | 24 |  |
| `SlotDetailTests.cs` | 25 | 27 | 2 | 23 |  |
| `StudentDetailTests.cs` | 24 | 35 | 0 | 4 |  |
| `LandingLayoutTests.cs` | 23 | 32 | 8 | 3 |  |
| `SpaceBookingSettingsBodyTests.cs` | 22 | 12 | 6 | 6 | да |
| `SessionInterestDetailTests.cs` | 22 | 18 | 0 | 0 |  |
| `CalendarSessionProposalTests.cs` | 21 | 35 | 7 | 2 |  |
| `PersonalNotificationsPageTests.cs` | 21 | 26 | 0 | 22 |  |
| `LauncherSheetTests.cs` | 21 | 19 | 1 | 0 |  |
| `FindSpacePageTests.cs` | 20 | 26 | 1 | 22 |  |
| `CreateLearningPathPageTests.cs` | 19 | 4 | 13 | 11 |  |
| `FlowDateTimeFieldTests.cs` | 19 | 51 | 5 | 1 |  |
| `BookingWidgetSettingsTests.cs` | 19 | 47 | 8 | 1 | да |
| `AuditLogPageTests.cs` | 19 | 23 | 0 | 10 |  |
| `StorefrontDiscoveryGraphTests.cs` | 19 | 10 | 0 | 4 |  |
| `BookingDetailTests.cs` | 18 | 14 | 6 | 4 | да |
| `PractitionerDetailContentTests.cs` | 18 | 31 | 0 | 0 |  |
| `InstructorsPageTests.cs` | 18 | 62 | 0 | 0 |  |
| `PrivacyRequestQueuePageTests.cs` | 18 | 14 | 0 | 41 |  |
| `DisciplineMultiSelectTests.cs` | 17 | 35 | 0 | 0 |  |
| `FlowConfirmStepTests.cs` | 17 | 3 | 0 | 0 |  |
| `HostOnboardingPageTests.cs` | 17 | 30 | 7 | 34 |  |
| `FlowFeedComponentsTests.cs` | 17 | 34 | 4 | 16 |  |
| `BookingSettingsBodyTests.cs` | 17 | 13 | 13 | 6 | да |
| `ImportSchedulePageTests.cs` | 17 | 5 | 2 | 13 |  |
| `OptionPickerPopoverTests.cs` | 17 | 40 | 0 | 0 |  |
| `FeedHeaderSearchTests.cs` | 16 | 21 | 0 | 3 |  |
| `SettingsPageHostFacetTests.cs` | 16 | 16 | 6 | 8 |  |
| `FlowLineFieldTests.cs` | 16 | 36 | 0 | 0 |  |
| `ProfileGalleryEditBodyTests.cs` | 16 | 26 | 4 | 0 |  |
| `FlowWrapperComponentTests.cs` | 16 | 1 | 7 | 33 |  |
| `FlowUploadCropTests.cs` | 15 | 23 | 1 | 0 |  |
| `PublicContentPageTests.cs` | 15 | 13 | 6 | 3 |  |
| `LegalDocumentAuthoringPageTests.cs` | 15 | 20 | 0 | 32 | да |
| `FeedbackQueuePageTests.cs` | 15 | 52 | 2 | 4 |  |
| `PlanComparisonPageTests.cs` | 15 | 15 | 1 | 10 |  |
| `FlowRoleBadgeTests.cs` | 14 | 31 | 2 | 0 |  |
| `FlowTimeFieldTests.cs` | 14 | 9 | 0 | 2 |  |
| `PlatformContentPublicPageTests.cs` | 14 | 4 | 6 | 6 |  |
| `ProfileComponentTests.cs` | 14 | 20 | 0 | 2 |  |
| `PractitionersPageTests.cs` | 14 | 49 | 0 | 6 |  |
| `VenuelessBookingPageTests.cs` | 13 | 28 | 0 | 4 | да |
| `PractitionerDetailRecommendationTests.cs` | 13 | 9 | 4 | 1 |  |
| `EnrollmentDetailTests.cs` | 13 | 24 | 0 | 2 |  |
| `TrustReflectionPageTests.cs` | 13 | 2 | 0 | 24 |  |
| `CollaborationsPageTests.cs` | 13 | 15 | 5 | 5 |  |
| `SocialLinksTests.cs` | 12 | 23 | 3 | 0 |  |
| `PractitionerDetailTeacherEstablishTests.cs` | 12 | 14 | 1 | 0 |  |
| `LegalDocumentPageTests.cs` | 12 | 15 | 0 | 4 |  |
| `RentChargeDetailTests.cs` | 12 | 8 | 0 | 2 |  |
| `DebtDetailTests.cs` | 12 | 14 | 0 | 6 |  |
| `FlowAvatarTests.cs` | 11 | 1 | 0 | 0 |  |
| `FlowDockMenuTests.cs` | 11 | 32 | 0 | 0 |  |
| `FlowCardPastMarkSubjectLawTests.cs` | 11 | 7 | 0 | 0 |  |
| `FlowAccountMenuTests.cs` | 11 | 32 | 5 | 0 |  |
| `FlowRingTests.cs` | 11 | 14 | 0 | 14 |  |
| `MainLayoutActiveFacetTests.cs` | 10 | 2 | 0 | 0 |  |
| `EditPlatformContentPageTests.cs` | 10 | 4 | 4 | 10 |  |
| `OrderDetailTests.cs` | 10 | 11 | 0 | 2 |  |
| `FlowMasterDetailTests.cs` | 10 | 0 | 0 | 7 |  |
| `MainLayoutTests.cs` | 10 | 18 | 0 | 3 |  |
| `FlowCreatePanelTests.cs` | 10 | 12 | 0 | 0 |  |
| `FeedPageBookingsCreateKeyTests.cs` | 10 | 19 | 0 | 0 | да |
| `PlatformHomePageTests.cs` | 10 | 24 | 0 | 2 |  |
| `SeoPreviewCardTests.cs` | 10 | 17 | 0 | 0 |  |
| `MessengerSettingsBodyTests.cs` | 10 | 14 | 0 | 3 |  |
| `SettingsPageTeacherFacetTests.cs` | 10 | 5 | 2 | 7 |  |
| `PlatformRolesPageTests.cs` | 10 | 33 | 0 | 4 |  |
| `IndividualSessionSurfacesTests.cs` | 10 | 19 | 0 | 1 |  |
| `EditContentPageTests.cs` | 10 | 6 | 6 | 16 |  |
| `EventCreateModeSwitchTests.cs` | 9 | 11 | 0 | 0 |  |
| `SignInErrorBannerTests.cs` | 9 | 9 | 3 | 2 | да |
| `InstallPromptTests.cs` | 9 | 0 | 0 | 0 |  |
| `PractitionerDetailCollaborationDockTests.cs` | 9 | 0 | 0 | 0 |  |
| `PractitionerDetailRecipientRecommendationTests.cs` | 9 | 15 | 3 | 1 |  |
| `TelegramSettingsBodyTests.cs` | 9 | 15 | 2 | 3 |  |
| `TeacherContactConsentTests.cs` | 9 | 4 | 3 | 0 |  |
| `CookieConsentTests.cs` | 8 | 1 | 0 | 0 |  |
| `FlowClientPickerTests.cs` | 8 | 12 | 11 | 0 |  |
| `SocialLinksSettingsTests.cs` | 8 | 8 | 1 | 5 |  |
| `FlowRingGestureTests.cs` | 8 | 5 | 0 | 0 |  |
| `CalendarDayRowTests.cs` | 8 | 14 | 0 | 0 |  |
| `PasskeyPromptTests.cs` | 8 | 6 | 0 | 0 |  |
| `PrivacySettingsBodyTests.cs` | 8 | 18 | 0 | 6 |  |
| `VenuesPageTests.cs` | 8 | 22 | 0 | 0 |  |
| `InstructorsSettingsBodyTests.cs` | 8 | 18 | 0 | 1 |  |
| `WhatsNewPageTests.cs` | 8 | 20 | 2 | 0 |  |
| `AuthProviderButtonsTests.cs` | 8 | 14 | 4 | 6 | да |
| `CalendarPageTests.cs` | 8 | 31 | 1 | 0 |  |
| `PaymentFigureRowTests.cs` | 8 | 6 | 0 | 0 | да |
| `EditVenuelessEventPageTests.cs` | 8 | 11 | 3 | 1 |  |
| `SignInBookingContextTests.cs` | 8 | 9 | 1 | 0 | да |
| `IntegrationsOperabilityPageTests.cs` | 8 | 3 | 0 | 15 |  |
| `ProposeHostLeasePageTests.cs` | 7 | 12 | 0 | 0 |  |
| `FeedPageTrustTests.cs` | 7 | 9 | 1 | 7 |  |
| `FlowNoticesTests.cs` | 7 | 14 | 0 | 0 |  |
| `RoleIconTests.cs` | 7 | 0 | 0 | 0 |  |
| `AuthFunnelLangThemeTests.cs` | 7 | 2 | 1 | 0 | да |
| `GoogleCalendarSettingsBodyTests.cs` | 7 | 11 | 0 | 3 |  |
| `ProfileEventRowTests.cs` | 7 | 11 | 1 | 2 |  |
| `CreatePlatformContentPageTests.cs` | 7 | 3 | 8 | 8 |  |
| `FeedPageClientsTests.cs` | 7 | 22 | 0 | 2 |  |
| `SettingsPageGatesTests.cs` | 7 | 24 | 0 | 0 |  |
| `RoomsSettingsBodyTests.cs` | 7 | 14 | 0 | 1 |  |
| `MembershipPlansSettingsBodyTests.cs` | 6 | 6 | 4 | 3 |  |
| `CatalogBodyTenantReloadTests.cs` | 6 | 0 | 0 | 4 |  |
| `FlowCardAccentLetterEntityLawTests.cs` | 6 | 6 | 0 | 0 |  |
| `PlaceSuggestFieldTests.cs` | 6 | 7 | 2 | 3 |  |
| `SpaceDetailTests.cs` | 6 | 7 | 0 | 1 |  |
| `IntegrationsSettingsBodyTests.cs` | 6 | 4 | 1 | 3 |  |
| `AssistRowTests.cs` | 6 | 16 | 0 | 0 |  |
| `AccountKeyGateTests.cs` | 6 | 0 | 0 | 0 |  |
| `CreditDetailTests.cs` | 6 | 6 | 0 | 2 |  |
| `FeedPageAchievementsTests.cs` | 6 | 13 | 2 | 5 |  |
| `NotificationsOperabilityPageTests.cs` | 6 | 2 | 0 | 12 |  |
| `SignInDoorChannelsTests.cs` | 6 | 9 | 0 | 1 | да |
| `FeedPageItemDeepLinkTests.cs` | 6 | 3 | 0 | 0 |  |
| `FeedPageClassesFoldTests.cs` | 6 | 14 | 2 | 11 |  |
| `ContentBlockEditorTests.cs` | 6 | 11 | 2 | 4 |  |
| `ConversionLeadsPageTests.cs` | 6 | 16 | 1 | 4 |  |
| `PractitionerDetailDisciplineEyebrowTests.cs` | 5 | 7 | 0 | 0 |  |
| `StuckOutboxPageTests.cs` | 5 | 3 | 0 | 9 |  |
| `EntityPickerWrapperLocalizationTests.cs` | 5 | 0 | 0 | 10 |  |
| `LearningPathsSettingsBodyTests.cs` | 5 | 4 | 0 | 0 |  |
| `TerminalChargeReturnPageTests.cs` | 5 | 3 | 0 | 6 |  |
| `ShopSettingsBodyTests.cs` | 5 | 3 | 0 | 0 |  |
| `EnrolSheetTests.cs` | 5 | 10 | 0 | 0 |  |
| `FlowSegmentedTests.cs` | 5 | 10 | 0 | 0 |  |
| `SchedulePageTests.cs` | 5 | 10 | 0 | 2 |  |
| `FeedPageSpacesTests.cs` | 5 | 12 | 0 | 7 |  |
| `CollaborationRequestDetailTests.cs` | 5 | 9 | 0 | 0 |  |
| `MetricsPageTests.cs` | 5 | 5 | 0 | 10 |  |
| `StoredPaymentMethodsBodyTests.cs` | 5 | 22 | 0 | 1 | да |
| `DataDeletionPageTests.cs` | 5 | 10 | 0 | 1 |  |
| `FlowEmptyErrorStateTests.cs` | 5 | 5 | 0 | 3 |  |
| `FeedPageEnrollmentsTests.cs` | 5 | 13 | 0 | 2 |  |
| `GalleryTests.cs` | 5 | 5 | 0 | 0 |  |
| `MembershipDetailTests.cs` | 5 | 10 | 0 | 1 |  |
| `ContactsPageTests.cs` | 5 | 6 | 1 | 2 |  |
| `HostOwnProfileNoTeacherRouteTests.cs` | 5 | 0 | 1 | 6 |  |
| `StudentProfileMembershipTests.cs` | 5 | 11 | 0 | 2 |  |
| `SettingsPageStudentFacetTests.cs` | 5 | 4 | 1 | 1 |  |
| `JoinWaitlistSheetTests.cs` | 4 | 6 | 0 | 0 |  |
| `CreateClientPageTests.cs` | 4 | 8 | 6 | 1 |  |
| `SignInPhoneHeldRefusalOpensEmailSheetTests.cs` | 4 | 5 | 2 | 0 | да |
| `FeedbackFormStateTests.cs` | 4 | 8 | 6 | 0 |  |
| `HomeHeroCtaHierarchyTests.cs` | 4 | 0 | 0 | 0 |  |
| `ContentPagesSettingsBodyTests.cs` | 4 | 3 | 0 | 0 |  |
| `ClientDetailTests.cs` | 4 | 0 | 0 | 0 |  |
| `FlowCardStatusMarkTests.cs` | 4 | 6 | 0 | 0 |  |
| `FirstRunNudgesTests.cs` | 4 | 1 | 0 | 2 |  |
| `SignInIntentLineTests.cs` | 4 | 5 | 0 | 1 | да |
| `FlowEntityPickerTests.cs` | 4 | 7 | 0 | 2 |  |
| `RentChargesPageTests.cs` | 4 | 2 | 1 | 4 |  |
| `StudioShopPageTests.cs` | 4 | 8 | 0 | 1 |  |
| `MeFoldRedirectTests.cs` | 4 | 0 | 0 | 0 |  |
| `ForgotPasswordLanguageSwitcherTests.cs` | 4 | 11 | 0 | 0 |  |
| `PublicCalendarFeedSettingsBodyTests.cs` | 4 | 14 | 0 | 1 |  |
| `CreateBookingPageTests.cs` | 4 | 0 | 0 | 3 | да |
| `PractitionerDetailInviteInstructorPickerTests.cs` | 4 | 1 | 0 | 2 |  |
| `AppearanceSettingsBodyTests.cs` | 4 | 6 | 1 | 0 |  |
| `FeedItemMetaIconLawTests.cs` | 4 | 1 | 0 | 0 |  |
| `StudioPublicHomeFollowTests.cs` | 4 | 3 | 0 | 0 |  |
| `FlowDockLockTests.cs` | 4 | 4 | 1 | 6 |  |
| `SendNotificationSheetTests.cs` | 4 | 1 | 1 | 2 |  |
| `FlowFeedToolbarTests.cs` | 3 | 9 | 0 | 0 |  |
| `SettingsStubBodyTests.cs` | 3 | 1 | 1 | 3 |  |
| `AccountLayoutTests.cs` | 3 | 1 | 0 | 0 |  |
| `FlowLanguageSwitcherTests.cs` | 3 | 3 | 1 | 0 |  |
| `FlowCardAvatarAndMetaTests.cs` | 3 | 3 | 1 | 0 |  |
| `FlowSheetTests.cs` | 3 | 3 | 1 | 0 |  |
| `FeedPageInterestFirstLoadTests.cs` | 3 | 4 | 0 | 0 |  |
| `FlowSheetFocusTests.cs` | 3 | 0 | 0 | 0 |  |
| `MembershipPlansRedirectTests.cs` | 3 | 0 | 0 | 0 |  |
| `AuthConsentFooterLinksTests.cs` | 3 | 3 | 0 | 0 | да |
| `PractitionerProfilePageViewPublicTests.cs` | 3 | 6 | 0 | 1 |  |
| `WaitlistDetailTests.cs` | 3 | 6 | 0 | 1 |  |
| `ConversionFormStateTests.cs` | 3 | 8 | 7 | 0 |  |
| `FlowParticipantsTests.cs` | 3 | 8 | 0 | 1 |  |
| `LearningPathFeedRowTests.cs` | 3 | 5 | 0 | 0 |  |
| `FeedPagePersistentDiscoveryRowsTests.cs` | 3 | 3 | 0 | 0 |  |
| `FeedPageRingCountTests.cs` | 3 | 12 | 0 | 0 |  |
| `JsModuleDisposalSwallowsCircuitDropTests.cs` | 3 | 0 | 0 | 0 |  |
| `ResetPasswordLanguageSwitcherTests.cs` | 3 | 8 | 0 | 0 |  |
| `HostLeaseClientClassesTests.cs` | 3 | 0 | 0 | 0 |  |
| `StudentDisciplinesHardGateTests.cs` | 3 | 1 | 0 | 0 |  |
| `FlowFeedAssistTests.cs` | 3 | 5 | 0 | 2 |  |
| `RoleBadgeActivationRowTests.cs` | 3 | 5 | 0 | 0 |  |
| `FeedPagePractitionerRecommendationLinkTests.cs` | 3 | 1 | 0 | 0 |  |
| `FlowTextareaTests.cs` | 3 | 7 | 0 | 0 |  |
| `CompleteFacebookSignupLanguageSwitcherTests.cs` | 3 | 9 | 0 | 0 |  |
| `FlowFieldRowTests.cs` | 2 | 4 | 0 | 0 |  |
| `AnalyticsBoundaryTests.cs` | 2 | 0 | 0 | 0 |  |
| `FlowFeedTerminusTests.cs` | 2 | 5 | 0 | 0 |  |
| `InlineStyleLedgerTests.cs` | 2 | 0 | 0 | 0 |  |
| `FlowPlateTests.cs` | 2 | 1 | 0 | 1 |  |
| `RedirectToSignInTests.cs` | 2 | 0 | 0 | 0 | да |
| `DockGuideKeyLocalizationTests.cs` | 2 | 1 | 0 | 1 |  |
| `FlowWordmarkTests.cs` | 2 | 2 | 1 | 1 |  |
| `LearningPathDetailTests.cs` | 2 | 2 | 0 | 0 |  |
| `EventTimingFieldsTests.cs` | 2 | 7 | 0 | 0 |  |
| `AuthFunnelInFlowKeyTests.cs` | 2 | 4 | 1 | 0 | да |
| `FlowCardGuestInstructorTests.cs` | 2 | 2 | 0 | 0 | да |
| `HostCalendarPageTests.cs` | 1 | 0 | 0 | 0 |  |
| `FeedPageStaleLoadTests.cs` | 1 | 2 | 0 | 3 |  |
| `InviteCollaborationPageTests.cs` | 1 | 0 | 0 | 0 |  |
| `LegacySettingsRoutesTests.cs` | 1 | 0 | 0 | 0 |  |
| `MainLayoutLocalizationTests.cs` | 1 | 1 | 0 | 0 |  |
| `PractitionerBrowsePageTests.cs` | 1 | 0 | 0 | 0 |  |
| `DockSaveRepaintsTheBodyTests.cs` | 1 | 3 | 0 | 0 |  |
| `PractitionerProfilePageTaughtListTests.cs` | 1 | 5 | 0 | 0 |  |
| `TrustLedgerPageTests.cs` | 1 | 0 | 0 | 0 |  |
| `PaymentsPageTests.cs` | 1 | 0 | 0 | 0 | да |
| `DiscoverPageTests.cs` | 1 | 0 | 0 | 0 |  |
| `SpacesPageTests.cs` | 1 | 0 | 0 | 0 |  |
| `FeedPageStudioBusinessCellsTests.cs` | 1 | 0 | 0 | 0 |  |
| `FlowIconTests.cs` | 1 | 0 | 0 | 0 |  |
| `MediaLibraryPageTests.cs` | 1 | 0 | 0 | 0 |  |
| `StudentPaymentsCategoryReachableTests.cs` | 1 | 1 | 0 | 0 | да |
| `EditProfilePageTests.cs` | 1 | 1 | 0 | 0 |  |
| `HostLeasesPageTests.cs` | 1 | 0 | 0 | 0 |  |

## Поведение — переписать на роль/текст/`data-testid` (17)

| Файл | Тестов | class | stable | markup |
|---|---|---|---|---|
| `EmailLetterComposerTests.cs` | 47 | 0 | 1 | 0 |
| `PersonalInfoSettingsBodyTests.cs` | 36 | 41 | 59 | 17 |
| `CheckoutPageTests.cs` | 27 | 19 | 27 | 6 |
| `CreateMembershipPlanPageTests.cs` | 12 | 8 | 37 | 0 |
| `MembershipPagesTests.cs` | 10 | 1 | 17 | 3 |
| `CreateStudioInstructorPageTests.cs` | 10 | 4 | 8 | 0 |
| `CreateProductPageTests.cs` | 8 | 3 | 17 | 0 |
| `OptionPickerTests.cs` | 8 | 4 | 8 | 0 |
| `RegisterFormStateTests.cs` | 7 | 7 | 9 | 0 |
| `PractitionerProfilePageAvatarUploadTests.cs` | 6 | 4 | 6 | 0 |
| `CompletePhoneSignupNameFieldTests.cs` | 6 | 1 | 7 | 0 |
| `CreateContentPageTests.cs` | 5 | 0 | 6 | 4 |
| `LandingScopeFieldTests.cs` | 5 | 2 | 2 | 0 |
| `CreateHallPageTests.cs` | 5 | 2 | 11 | 0 |
| `MeFeedbackPageTests.cs` | 5 | 4 | 8 | 0 |
| `LandingPageTests.cs` | 4 | 0 | 3 | 1 |
| `FlowThemeSwitchTests.cs` | 2 | 2 | 2 | 0 |

## Домен/приложение — не трогаем (228)

Поведение не меняется (D44-R4). Файлы (имена):

`AchievementsFeedSourceTests.cs`, `ActiveFacetRolesTests.cs`, `AddEventParticipantOnVenuelessBookingConfirmedHandlerTests.cs`, `AdminMoneyDisplayTests.cs`, `AttendanceAdminClientConductAuthorityTests.cs`, `AttendanceHostRegisteredParticipantNotificationHandlerTests.cs`, `BookingChargeAmountTests.cs`, `BookingConfirmedNotificationHandlerTests.cs`, `BookingHostCancellationNotificationHandlerTests.cs`, `BookingHostNotifiedNotificationHandlerTests.cs`, `BookingParticipantCancellationNotificationHandlerTests.cs`, `BookingPaymentFlowResolverTests.cs`, `BookingPaymentMarkClientTests.cs`, `BookingPaymentStateTests.cs`, `BookingStudentNoteClientTests.cs`, `BookingStudentNoteErasureHandlerTests.cs`, `BookingsFeedSourceTests.cs`, `CalendarSyncRetryJobTests.cs`, `ChangelogParserTests.cs`, `ClassCheckoutClientTests.cs`, `ClassClosedNotificationAdapterTests.cs`, `ClassLifecycleSweeperTests.cs`, `ClassRosterClientTests.cs`, `ClientsFeedSourceTests.cs`, `CollaborationActivatedInstructorRosterHandlerTests.cs`, `CollaborationClientTests.cs`, `CollaborationEndedInstructorUnlinkHandlerTests.cs`, `CollaborationPartyResolverTests.cs`, `CollaborationRecommendationOutboxHandlerTests.cs`, `CollaborationRecommendedNotificationTests.cs`, `ConductorPhoneAddClientTests.cs`, `ContentMarkdownTests.cs`, `ConversionLeadNotificationHandlerTests.cs`, `DataExportPackageGdprErasureHandlerTests.cs`, `DefaultActiveFeedStoreMergeTests.cs`, `DemoTenantPaymentCopyTests.cs`, `DigestDispatchWorkerTests.cs`, `DiscoveryFeedSourceGuestInstructorTests.cs`, `DiscoverySlotFeedItemAccentSeparationTests.cs`, `DomainActionTests.cs`, `DomainErrorFieldsTests.cs`, `EmailConfirmationMailerTests.cs`, `EmailTemplateResolverTests.cs`, `EmptinessCalculatorTests.cs`, `EnrollmentClientScopeIsolationTests.cs`, `EnrollmentClientTeacherEnrolTests.cs`, `EntityPickerLoadGateTests.cs`, `EventDetailClientTests.cs`, `FacetRoutesTests.cs`, `FeedBookedCountEnrichmentTests.cs`, `FeedDayMarkerTests.cs`, `FeedDisplayPolicyTests.cs`, `FeedEyebrowPolicyTests.cs`, `FeedGroupLabelTests.cs`, `FeedGroupOrderTests.cs`, `FeedNotificationCellsTests.cs`, `FeedPlaceTests.cs`, `FeedRingFlushTests.cs`, `FeedSeriesCollapseTests.cs`, `FeedSlotMapperFaceTests.cs`, `FeedSourceScopeIsolationTests.cs`, `FeedWideOffsetTests.cs`, `FeedbackCapturedObservabilityLogHandlerTests.cs`, `FeedbackSubmissionNotificationHandlerTests.cs`, `FeedbackSubmitterNotificationHandlerTests.cs`, `FollowedFeedSourcesGuestInstructorTests.cs`, `FollowedPeopleFeedSourceTests.cs`, `FreeClassPrepayNoticeTests.cs`, `GamificationTriggerServiceTests.cs`, `GoogleCalendarSyncHandlersTests.cs`, `HomePageAuthLinksTests.cs`, `HostLeaseDtoTests.cs`, `HostLeaseFeedItemTests.cs`, `HostLeaseProposedNotificationHandlerTests.cs`, `HostLeasesFeedSourceTests.cs`, `IcalFeedRendererOnlineTests.cs`, `IndexNowSubmitterTests.cs`, `IntegrationsOperabilityAdminClientTests.cs`, `LandingDisciplinesInTaxonomyTests.cs`, `LandingFaqLicenceCopyTests.cs`, `LearningPathStepContentTests.cs`, `LearningPathsPointsHandlersTests.cs`, `LeasedHallFeedItemTests.cs`, `LeasedHallsFeedSourceTests.cs`, `LeasedHostGrantProjectionHandlerTests.cs`, `LegalDocumentPublicationHealthCheckTests.cs`, `LegalDocumentSeederTests.cs`, `LicenceContractSigningRequestOnActivationHandlerTests.cs`, `LoggingHeartbeatWorkerTests.cs`, `MembershipGrantOnSettlementHandlerTests.cs`, `MembershipOnPaymentCompletedHandlerTests.cs`, `MembershipPurchaseCancellationHandlerTests.cs`, `MembershipPurchaseCancellationOnAbandonmentLapseTests.cs`, `MembershipPurchaseOnOrderUnattemptedHandlerTests.cs`, `MembershipPurchaseOrderIdTests.cs`, `MembershipsFeedSourceTests.cs`, `MessengerNotificationDispatchWorkerTests.cs`, `MetricsAdminClientTests.cs`, `MiniAppCommitmentsTenantIsolationTests.cs`, `NewStudentsFeedSourceTests.cs`, `NotificationCultureTests.cs`, `NotificationLabelResolverTests.cs`, `NotificationTargetTests.cs`, `NotificationsAdminClientTests.cs`, `NotificationsFeedSourceTests.cs`, `NotificationsOperabilityAdminClientTests.cs`, `ObservabilityExtensionsTests.cs`, `OnlineJoinClientTests.cs`, `OnlineJoinDecisionTests.cs`, `OperatorAuditAdminClientTests.cs`, `OperatorAuditBridgeHandlerTests.cs`, `OperatorContextFactoryTests.cs`, `OperatorLockedSignInTests.cs`, `OrderOnBookingConfirmedHandlerTests.cs`, `OrderOnMembershipPurchaseRequestedHandlerTests.cs`, `OrderPlacedProvisionsPaymentsOrderHandlerTests.cs`, `OrdersFeedSourceTests.cs`, `OutstandingOrdersByPayeeInWindowTests.cs`, `OutstandingOrdersInWindowTests.cs`, `OverSettledOrderHostAlertHandlerTests.cs`, `OverSettledOrdersTests.cs`, `OwnRecommendationStatusMapperTests.cs`, `PageTitleSuffixTests.cs`, `ParticipantReminderSweeperTests.cs`, `PasswordResetMailerTests.cs`, `PastClassClientAccessTests.cs`, `PaymentHostNotificationHandlerTests.cs`, `PaymentRefundOwedHostAlertHandlerTests.cs`, `PaymentRefundOwedOnBookingCancellationHandlerTests.cs`, `PaymentRefundOwedOnOrderVoidedHandlerTests.cs`, `PaymentRefundOwedOnSettlementOfVoidedOrderHandlerTests.cs`, `PaymentRefundOwedOnShopOrderCancellationHandlerTests.cs`, `PaymentReminderSweeperTests.cs`, `PaymentsFeedSourceTests.cs`, `PeopleClientComposeTests.cs`, `PeriodActSigningRequestOnSettlementHandlerTests.cs`, `PhoneKeyedAccountBookingTests.cs`, `PlatformAccountsMergedTelegramBindingHandlerTests.cs`, `PlatformTelegramKeyboardTests.cs`, `PlatformTelegramVerificationHandlerTests.cs`, `PlatformWorkQueueClientTests.cs`, `PractitionerCalendarConflictClientTests.cs`, `PractitionerCalendarPullSyncTests.cs`, `PractitionerCalendarPushSyncHandlersTests.cs`, `PractitionerDiscoveryFeedSourceTests.cs`, `PractitionerFeedItemTests.cs`, `PractitionerIntegrationGdprErasureHandlerTests.cs`, `PractitionerScheduleClientTests.cs`, `PractitionersAdminClientTests.cs`, `PrivacyRequestNotificationHandlerTests.cs`, `PrivacyRequestRepositoryUnalertedTests.cs`, `ProCutoverGrandfatherBackfillSourceTests.cs`, `ProfileAuraBlendTests.cs`, `ProfileHeroFacetAndCssTests.cs`, `ProfileHeroStudioFaceTests.cs`, `ProfileMetaFormatterTests.cs`, `ProfilePracticeUnitsMergeTests.cs`, `PublicBookingGuestNameTests.cs`, `PublicClassInstructorTests.cs`, `PublicContentClientTests.cs`, `PublicOfferContentTests.cs`, `PublicPriceDisplayTests.cs`, `PublicScheduleClientFeedSubscribeTests.cs`, `PublicScheduleClientInstructorTests.cs`, `PublicScheduleClientTeacherAvatarTests.cs`, `PublicScheduleClientUpcomingByInstructorTests.cs`, `PublicSocialLinksOptionsTests.cs`, `PublicStudioDirectoryAmenityFilterTests.cs`, `QrCodeSvgTests.cs`, `QueryStringRedactionEnricherTests.cs`, `QuietHoursClockTests.cs`, `ReleaseAudienceMappingTests.cs`, `ReleaseNotePublishedNotificationHandlerTests.cs`, `ReleasePublicationWorkerTests.cs`, `ReleaseSeatOnOrderUnattemptedHandlerTests.cs`, `ReleaseSeatOnPaymentExpiryHandlerTests.cs`, `RentChargeClientTests.cs`, `RentChargeOnRentedOccurrenceHandlerTests.cs`, `RescheduleClientTests.cs`, `ScheduleAdminClientScopeIsolationTests.cs`, `ScheduleTimeFormatterTests.cs`, `SealedVisitConsumptionAdapterTests.cs`, `SeedImagesTests.cs`, `SelfServiceBookingCheckoutTests.cs`, `SessionInterestAcknowledgedNotificationTests.cs`, `SessionInterestNotificationTests.cs`, `SettingsRingFlushTests.cs`, `ShellDockStateTests.cs`, `ShellNoticesTests.cs`, `ShopOrderCheckoutClientTests.cs`, `SignInRequiredRequestShapeTests.cs`, `SignUpVisibilityTests.cs`, `SigningRequestBackfillTests.cs`, `SlotAttendanceProjectionTests.cs`, `SlotsFeedSourceTests.cs`, `SlotsFeedStatusKeyTests.cs`, `SpacesFeedSourceTests.cs`, `StateFormatterLocalizationTests.cs`, `StudentBookingClientTests.cs`, `StudentClientProvisioningTests.cs`, `StudentCommitmentFeedSourceTests.cs`, `StudentPaymentMethodsClientTests.cs`, `StudioAnnouncementHandlersTests.cs`, `StudioPublicHomeClientTests.cs`, `SubscriptionSubjectNotificationHandlerTests.cs`, `TeacherFeedSourceScopeIsolationTests.cs`, `TelegramBookingAdapterTests.cs`, `TelegramContactSharedHandlerTests.cs`, `TelegramNotificationDispatchWorkerTests.cs`, `TrialEligibilityLookupTests.cs`, `TrustLedgerFeedSourceTests.cs`, `TrustReflectionClientMapOutcomeTests.cs`, `TrustReflectionClientNothingToEvaluateTests.cs`, `TrustReflectionFeedSourceJoinableTests.cs`, `UnansweredPrivacyRequestSweepTests.cs`, `UnclosedOccurrenceReminderServiceTests.cs`, `UnclosedOccurrenceReminderSweeperTests.cs`, `UsableMembershipLookupTests.cs`, `UsersAdminClientTests.cs`, `WaitlistFeedSourceTests.cs`, `WaitlistPromotedNotificationHandlerTests.cs`, `WaitlistPromotionEligibilityTests.cs`, `WaitlistPromotionOnCancellationHandlerTests.cs`, `WalkInOwnPaymentOnSettlementHandlerTests.cs`, `WalkInPaymentClientBookingTests.cs`, `WalkInPaymentClientReturnUrlTests.cs`, `WalkInPaymentOrderIdTests.cs`, `WorkspaceTileIconsTests.cs`


## Гарды — вне этой задачи, см. #7811 (27)

`AdminFilterControlsGuardTests.cs`, `CalendarStickyHeaderCssGuardTests.cs`, `CreateSlotPageCssGuardTests.cs`, `DepthLadderAaFloorCssGuardTests.cs`, `DisciplineGateErrorBindingGuardTests.cs`, `FeedDayDividerDepthCssGuardTests.cs`, `FeedTopOccluderCssGuardTests.cs`, `FlowDataGridCssGuardTests.cs`, `FlowDockButtonKeyCssGuardTests.cs`, `FlowDockNavGuardTests.cs`, `FlowFieldRowCssGuardTests.cs`, `FlowInputCssGuardTests.cs`, `FlowRingLabelLineHeightGuardTests.cs`, `FlowUploadCssGuardTests.cs`, `FormsCanonGuardTests.cs`, `LandingFooterLinksWrapCssGuardTests.cs`, `LauncherSheetIconCssGuardTests.cs`, `NoChannelWordInUserCopyGuardTests.cs`, `PayPathBookingStatusGuardTests.cs`, `PublicListFixedWindowCssGuardTests.cs`, `ScopedCssRenderGuardTests.cs`, `SettingsBodySideInsetCssGuardTests.cs`, `SettingsMasterListDockReserveCssGuardTests.cs`, `StudioPublicHomeColumnBoundCssGuardTests.cs`, `StudioPublicHomeMarkFillCssGuardTests.cs`, `TestCulturePinGuardTests.cs`, `ThemeTokenCssGuardTests.cs`


## Оговорки

- Категория — автоматический первый проход по селекторам; пограничные (`behaviour-leaning`: stable ≥ structural) помечены как «переписать». Файл с доменным именем, но рендерящий компонент с class-селекторами, попадает в структуру/поведение, а не в «не трогать».
- `cut.Markup`-ассерт считается структурным, если совпадение по CSS-классу (`bk-error-box`), и поведенческим, если по видимому тексту — в таблице это столбец `markup`, различать при переписи построчно.
- Ничего не удалено этим PR (E0-T). Решения исполняются в PR переписи соответствующих страниц (P1–P5).

