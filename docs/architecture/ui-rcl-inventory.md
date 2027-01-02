# UI coupling inventory — what the Razor UI is injected with and which JavaScript it touches

Trace ID: TRC-PLAN-NET11-HYBRID-001

Task 1.1 of [`docs/planning/milestone-net11-blazor-hybrid.md`](../planning/milestone-net11-blazor-hybrid.md) §6 (#11825, epic #11822). It is the input of task 1.2 (the UI/host boundary ADR) and the number that epic 3's risk R8 asks for: how many `I*Client` interfaces need an HTTP implementation. The figures below are measured on `main`; the tables between the markers are written by the query, never by hand.

## Recompute

```bash
pwsh scripts/tooling/ui-rcl-inventory.ps1 -Out docs/architecture/ui-rcl-inventory.md
```

Without `-Out` the tables go to the terminal. It takes a few seconds and reads only tracked files (`git grep`). A change that adds an injected type, a client or a script moves a number; rerun it in the same PR.

## What the query counts

| Thing | Rule |
|---|---|
| Injected type | an `@inject` line in a `.razor`, or an `[Inject]` property in a `.razor`, `.razor.cs` or `.cs`, under `src/Web/FlowOS.Web`. The namespace is dropped, so `FlowOS.Web.Scheduling.StudioTime` and `StudioTime` are one type. |
| Where a type is declared | one scan of every `interface / class / record / struct / enum` under `src/`: Web, `src/BuildingBlocks`, a module (named), or the framework when no file declares it. |
| (a) UI service | a framework-neutral type (`IStringLocalizer`, `NavigationManager`, `ILogger`, `TimeProvider`) or a type declared in Web that is not a client. |
| (b) platform | a named list in the script: the JS runtime, `IPublicOrigin`, `IHttpContextAccessor`, data protection, configuration and options, the host environment, DI scope access, the authentication state, `UserManager`, the circuit's client address. |
| (c) data | every `I*Client`, and any injected type declared in a module or in the shared kernel. |
| Module types in a client's signatures | the identifiers inside the **interface body** of the client that some file under `src/Modules` declares. A type with a Web declaration of the same name is counted as Web. The implementation in the same file is not read. |

## Findings

<!-- ui-rcl-inventory:begin -->
### Summary (generated)

| Measure | Count |
|---|---|
| Distinct injected types (`@inject` and `[Inject]` in `src/Web/FlowOS.Web`) | 285 |
| Injections in total | 1499 |
| a · framework-neutral (Razor class library has them) | 4 types, 621 injections |
| a · UI service declared in Web | 68 types, 291 injections |
| b · platform / host | 13 types, 124 injections |
| c · data (`I*Client` or a module / shared-kernel type) | 200 types, 463 injections |
| `I*Client` interfaces declared in Web | 61 |
| `I*Client` injected at least once | 45 |
| `I*Client` whose interface body names a module type | 16 |
| `I*Client` whose interface body names only Web and shared-kernel types | 2 |
| `I*Client` whose interface body names neither | 43 |
| Modules named by at least one client interface | 9 |
| … of those, module types named come from: Application | 9 |
| … of those, module types named come from: Application + Domain | 4 |
| … of those, module types named come from: Domain | 3 |
| Distinct module types named in client signatures (Domain / Application) | 33 |
| … Application record | 12 |
| … Domain enum | 8 |
| … Application class | 6 |
| … Domain class | 3 |
| … Domain record | 3 |
| … Application enum | 1 |
| … of those, an aggregate or tenant-owned type (`ActOccurrence, Client, StudioInstructor`) | 3 |
| `I*Client` interfaces whose body names one of those aggregate types | 2 (IAttendanceAdminClient, IInstructorInvitationClient)  |
| Module or shared-kernel Domain/Application projects with a `FrameworkReference` (``) | 0 |
| Files using the JS runtime: razor / other C# | 36 / 5 |
| `wwwroot/js/*.js` files | 83 |
| … loaded by a `<script src>` in a razor file (host shell, not the component) | 42 |
| … imported as a module by C# (`js/<name>` or `OptionalJsModule.ImportAsync` with the bare name, no script tag) | 19 |
| … imported only by another JS file | 0 |
| … named nowhere in razor, C# or JS (`address-map-picker.js, calendar-prefs.js, chat-search.js, confirm-step.js, conversion-form.js, feedback-form.js, flow-calendar.js, flow-swipe-row.js, form-order.js, key-menu.js, key-row-fit.js, motion.js, offline.js, opt-overflow.js, option-popover.js, panel-focus.js, reveal.js, schedule-days.js, sheet-focus.js, slf-face.js, submit-form.js, team-mention.js`) | 22 |

### a-neutral (generated)

| Type | Injections | Declared in |
|---|---|---|
| `IStringLocalizer` | 356 | framework |
| `ILogger` | 134 | framework |
| `NavigationManager` | 95 | framework |
| `TimeProvider` | 36 | framework |

### a-ui (generated)

| Type | Injections | Declared in |
|---|---|---|
| `StudioTime` | 71 | web |
| `ShellDockState` | 56 | web |
| `ShellNotices` | 18 | web |
| `IPlatformAdminGate` | 13 | web |
| `IRequestContext` | 13 | web |
| `ActiveFacetRoles` | 11 | web |
| `IPlatformRoleGate` | 8 | web |
| `IAccountIdentityReader` | 6 | web |
| `IAdConversions` | 4 | web |
| `IViewportProbe` | 4 | web |
| `ShellActionsState` | 4 | web |
| `ShellSpaceNameState` | 4 | web |
| `NewsSwitchDefault` | 3 | web |
| `ShellGateState` | 3 | web |
| `AdPrivacyDoor` | 2 | web |
| `ConsentClient` | 2 | web |
| `GiftLinkRateLimiter` | 2 | web |
| `IActiveFeedStore` | 2 | web |
| `IAttributionReader` | 2 | web |
| `IClassCatalogueLinks` | 2 | web |
| `IDraftStore` | 2 | web |
| `IFeedReadState` | 2 | web |
| `IGuideCatalogue` | 2 | web |
| `IHelpCatalogue` | 2 | web |
| `IOfflineSnapshotStore` | 2 | web |
| `ISignInProviderAvailability` | 2 | web |
| `PhotonGeoSuggestionProvider` | 2 | web |
| `PractitionerGateState` | 2 | web |
| `PremisesWizardSession` | 2 | web |
| `PrerenderHandoff` | 2 | web |
| `ProposeSessionState` | 2 | web |
| `PublicBookingPhoneStandingRateLimiter` | 2 | web |
| `StudioHomeBeneathCache` | 2 | web |
| `AccountLockMessageComposer` | 1 | web |
| `AdminDisciplineGateState` | 1 | web |
| `EmbedCircuitCulture` | 1 | web |
| `EventWizardSession` | 1 | web |
| `HttpRequestContext` | 1 | web |
| `IChangelogSource` | 1 | web |
| `IClientNoteAccess` | 1 | web |
| `IClientPermissionCheck` | 1 | web |
| `IClientStorage` | 1 | web |
| `ICultureSource` | 1 | web |
| `IEmbedFrameAncestors` | 1 | web |
| `IFeedAssistProvider` | 1 | web |
| `IGoogleMapsEmbedKeyProbe` | 1 | web |
| `ILearningPathStepContent` | 1 | web |
| `ILinkedClientCommandLookup` | 1 | web |
| `IMyEventRows` | 1 | web |
| `INeedsActionRows` | 1 | web |
| `INextClassReader` | 1 | web |
| `INotificationLabelResolver` | 1 | web |
| `InvitationLandingResolver` | 1 | web |
| `IPhoneClaimService` | 1 | web |
| `IPlatformConsentResolver` | 1 | web |
| `IPlatformConsentStanding` | 1 | web |
| `IPremisesHallCreator` | 1 | web |
| `IPremisesSpaceCreator` | 1 | web |
| `ISpaceOwnerGuard` | 1 | web |
| `PendingSlotId` | 1 | web |
| `PersonAchievementsOverviewReader` | 1 | web |
| `PushAskPrompt` | 1 | web |
| `ShellAccountSignal` | 1 | web |
| `SupportContactResolver` | 1 | web |
| `TeacherInvitationRateLimiter` | 1 | web |
| `TeacherPageReader` | 1 | web |
| `TrialEligibilityLookup` | 1 | web |
| `UsableMembershipLookup` | 1 | web |

### b-platform (generated)

| Type | Injections | Declared in |
|---|---|---|
| `IPublicOrigin` | 36 | web |
| `IJSRuntime` | 35 | framework |
| `IOptions` | 13 | framework |
| `IServiceProvider` | 10 | framework |
| `IDataProtectionProvider` | 6 | framework |
| `PublicBookingCircuitClientIp` | 6 | web |
| `IAuthenticationSchemeProvider` | 4 | framework |
| `IConfiguration` | 4 | framework |
| `AuthenticationStateProvider` | 3 | framework |
| `IHostEnvironment` | 2 | framework |
| `IServiceScopeFactory` | 2 | framework |
| `PersistentComponentState` | 2 | framework |
| `UserManager` | 1 | framework |

### c-data: types that are not `I*Client` (generated)

| Type | Injections | Declared in |
|---|---|---|
| `IReleaseFlagGate` | 47 | buildingblocks |
| `IDisciplineTaxonomyReader` | 15 | buildingblocks |
| `ICityReference` | 11 | buildingblocks |
| `ICatalogueReader` | 10 | buildingblocks |
| `SendPhoneVerificationCodeHandler` | 2 | module:Platform |
| `CreateBookingHandler` | 1 | module:Booking |
| `GenerateOnlineCheckoutHandler` | 1 | module:Payments |
| `GetBookingByIdQueryHandler` | 1 | module:Booking |
| `GetPaymentStatusByOrderIdQueryHandler` | 1 | module:Payments |
| `GiveMarketingConsentHandler` | 1 | module:CRM |
| `IClientRepository` | 1 | module:CRM |
| `IPaymentProviderRegistry` | 1 | module:Payments |
| `IsActorSlotInstructorHandler` | 1 | module:Scheduling |
| `ISmsChannelAvailability` | 1 | module:Platform |
| `ITelegramSignInCodeRepository` | 1 | module:Telegram |
| `ITenantStatusQuery` | 1 | module:Platform |
| `IWaitlistRepository` | 1 | module:Booking |
| `JoinWaitlistHandler` | 1 | module:Booking |
| `PowerOutageWindowReader` | 1 | module:Integrations |
| `ResolveOrCreateLinkedClientHandler` | 1 | module:CRM |
| `ResolveOrCreateUnlinkedClientHandler` | 1 | module:CRM |
| `VerifyPhoneVerificationCodeHandler` | 1 | module:Platform |

### c-data: modules named in `I*Client` signatures (generated)

| Module | Clients naming it |
|---|---|
| CRM | 5 |
| Platform | 3 |
| Practitioner | 3 |
| Relationships | 3 |
| Attendance | 1 |
| Booking | 1 |
| Notifications | 1 |
| Payments | 1 |
| Scheduling | 1 |

### c-data: clients naming a module Infrastructure type (generated)

| Client | Infrastructure types in its interface body |
|---|---|

### c-data: the `I*Client` interfaces (generated)

| Client | File | Injected | Module types in its signatures | Shared-kernel types |
|---|---|---|---|---|
| `IAttendanceAdminClient` | Attendance/AttendanceAdminClient.cs | 1 | Attendance, CRM, Practitioner | 2 |
| `IConductorPhoneAddClient` | Attendance/ConductorPhoneAddClient.cs | 1 | — | 0 |
| `ISlotAttendanceProjectionClient` | Attendance/SlotAttendanceProjectionClient.cs | 0 | — | 0 |
| `IWalkInAdmissionClient` | Attendance/WalkInAdmissionClient.cs | 0 | — | 0 |
| `IWalkInPaymentClient` | Attendance/WalkInPaymentClient.cs | 1 | Payments | 0 |
| `ISigningClient` | Billing/SigningClient.cs | 1 | Platform | 0 |
| `IBookingPersonalLinkClient` | Booking/BookingPersonalLinkClient.cs | 3 | — | 0 |
| `IClassRosterClient` | Booking/ClassRosterClient.cs | 1 | — | 0 |
| `IOnlineJoinClient` | Booking/IOnlineJoinClient.cs | 0 | Booking | 0 |
| `IOwnClassAddClient` | Booking/OwnClassAddClient.cs | 0 | — | 0 |
| `IOwnClassRosterClient` | Booking/OwnClassRosterClient.cs | 1 | — | 0 |
| `IClassCatalogueClient` | ClassCatalogue/ClassCatalogueClient.cs | 1 | — | 0 |
| `IClientAwaitingPaymentClient` | CRM/ClientAwaitingPaymentClient.cs | 0 | CRM | 1 |
| `IClientMembershipsClient` | CRM/ClientMembershipsClient.cs | 0 | CRM | 0 |
| `IWidgetBookingClient` | Embed/WidgetBookingClient.cs | 1 | CRM | 0 |
| `IWaiterHintClient` | Feed/WaiterHintClient.cs | 1 | — | 0 |
| `IViewerProfileCityClient` | Geo/ViewerProfileCityClient.cs | 0 | — | 0 |
| `IAdPrivacyClient` | Integrations/IAdPrivacyClient.cs | 3 | — | 0 |
| `IPlanSeriesClient` | LearningPaths/PlanSeriesClient.cs | 1 | — | 0 |
| `IFindHallClient` | Leasing/FindHallClient.cs | 1 | — | 0 |
| `IHallRentClient` | Leasing/HallRentClient.cs | 1 | — | 0 |
| `IHallSeekMatchCardClient` | Leasing/HallSeekMatchCardClient.cs | 1 | — | 0 |
| `IMembershipUsageClient` | Memberships/MembershipUsageClient.cs | 1 | — | 0 |
| `IMessengerConnectClient` | Messenger/MessengerConnectClient.cs | 0 | — | 0 |
| `IClassMoneyClient` | Notifications/ActionItems/ClassMoneyClient.cs | 1 | — | 0 |
| `ITeacherOverviewClient` | Overview/TeacherOverviewClient.cs | 1 | — | 0 |
| `IBookingPaymentMarkClient` | Payments/BookingPaymentMarkClient.cs | 0 | — | 0 |
| `IClassCheckoutClient` | Payments/ClassCheckoutClient.cs | 1 | CRM | 0 |
| `IMembershipExtensionPaymentClient` | Payments/MembershipExtensionPaymentClient.cs | 1 | — | 0 |
| `IPayLinkClient` | Payments/PayLinkClient.cs | 1 | — | 0 |
| `IPlatformIntegrationsAdminClient` | Platform/IntegrationsOperabilityAdminClient.cs | 1 | — | 0 |
| `IMetricsAdminClient` | Platform/MetricsAdminClient.cs | 1 | Platform | 0 |
| `INearbyStudioDirectoryClient` | Platform/NearbyStudioDirectoryClient.cs | 0 | — | 1 |
| `IPlatformNotificationsAdminClient` | Platform/NotificationsOperabilityAdminClient.cs | 0 | — | 0 |
| `IPlatformAttentionClient` | Platform/PlatformAttentionClient.cs | 1 | — | 0 |
| `IPlatformNotificationDeliveryClient` | Platform/PlatformNotificationDeliveryClient.cs | 1 | Notifications | 1 |
| `IPlatformOutboxAdminClient` | Platform/PlatformOutboxAdminClient.cs | 1 | — | 1 |
| `IPlatformProvidersClient` | Platform/PlatformProvidersClient.cs | 1 | Platform | 1 |
| `IPlatformWeekClient` | Platform/PlatformWeekClient.cs | 3 | — | 0 |
| `IConductedClassesClient` | Practitioner/ConductedClassesClient.cs | 0 | — | 0 |
| `IInstructorInvitationClient` | Practitioner/InstructorInvitationClient.cs | 2 | Practitioner, Scheduling | 0 |
| `IPractitionerGoogleCalendarClient` | Practitioner/IPractitionerGoogleCalendarClient.cs | 1 | — | 0 |
| `IPractitionerDisciplineDetailClient` | Practitioner/PractitionerClient.cs | 1 | Practitioner | 0 |
| `ITeacherPaymentClient` | Practitioner/TeacherPaymentClient.cs | 0 | — | 0 |
| `IPosterClient` | Presentation/PosterClient.cs | 2 | — | 0 |
| `IProfileHeroClient` | Profile/ProfileHeroClient.cs | 0 | — | 0 |
| `ICollaborationRecommendationClient` | Relationships/ICollaborationRecommendationClient.cs | 2 | Relationships | 0 |
| `ISeekFormClient` | Relationships/ISeekFormClient.cs | 2 | Relationships | 0 |
| `IPublicDemandClient` | Relationships/PublicDemandClient.cs | 2 | Relationships | 0 |
| `IPublicTeacherSeekClient` | Relationships/PublicTeacherSeekClient.cs | 1 | — | 0 |
| `ISeriesDatesClient` | Relationships/SeriesDatesClient.cs | 1 | — | 0 |
| `ISpaceLeadClient` | Relationships/SpaceLeadClient.cs | 1 | — | 0 |
| `ISpaceSessionRequestClient` | Relationships/SpaceSessionRequestClient.cs | 2 | — | 0 |
| `IEventAccessClient` | Scheduling/IEventAccessClient.cs | 1 | — | 0 |
| `ISignUpListClient` | Scheduling/SignUpListClient.cs | 1 | — | 0 |
| `ISpaceAlarmNearClient` | Scheduling/SpaceAlarmNearClient.cs | 1 | — | 0 |
| `ISpaceMembershipCoverageClient` | Scheduling/SpaceMembershipCoverageClient.cs | 0 | — | 0 |
| `ISpaceSettingsFactsClient` | Settings/SpaceSettingsFactsClient.cs | 1 | — | 0 |
| `ITeacherSettingsFactsClient` | Settings/TeacherSettingsFactsClient.cs | 1 | — | 0 |
| `IAccountContactClient` | Student/AccountContactClient.cs | 0 | — | 0 |
| `IPlatformTelegramVerificationClient` | Telegram/PlatformTelegramVerificationClient.cs | 1 | — | 0 |

<!-- ui-rcl-inventory:end -->

## What the numbers say

- **The plan's figures were low.** The plan estimated ≈190 injected clients and 68 JS-interop files. Measured: 212 `I*Client` interfaces are declared in Web and 196 of them are injected at least once; 79 `.razor` files and 8 other C# files use the JS runtime, and `wwwroot/js` holds 72 files. Risk R8 should read 196 (not ≈172) as the upper bound of HTTP implementations; the student slice will need a subset.
- **Platform coupling is narrow.** Thirteen types, 173 injections, and `IJSRuntime` is 77 of them. `IPublicOrigin` (41) and the options and configuration types are the others. Everything else a component needs is either a neutral framework type or a Web-declared service.
- **Data coupling is wide but shallow in signatures.** 110 client interfaces name a module type in their signatures (21 modules; Platform, Relationships, Scheduling and Payments lead); 96 name nothing outside Web and could move to a contracts assembly with no module reference; 6 name only Web and shared-kernel types. Of the 110, 49 name only `*.Application` types, 18 only `*.Domain` types and 43 both; none names an `*.Infrastructure` type. This is the figure task 1.2 weighs (ADR-0033).
- **Eighteen module types are injected straight from a `.razor` file** (handlers, repositories and readers: `CreateBookingHandler`, `JoinWaitlistHandler`, `IClientRepository`, …, 19 injections). They bypass the client layer, so they are not covered by the scope-isolation rule of ADR-0014 and each needs a client, or moves to one, before the UI can leave the host. The list is the `c-data: types that are not I*Client` table above, rows declared in a `module:` project.
- **Four shared-kernel types** (`IReleaseFlagGate`, `IDisciplineTaxonomyReader`, `ICatalogueReader`, `ICityReference`) are injected 107 times. They are reachable from a library without a module reference; whether the readers' implementations stay in the host is a decision for 1.2.
- **JavaScript splits in two.** 38 files are loaded by a `<script src>` in a razor file, in practice the host shell (`App.razor`) and the public pages: they stay with the host. 32 are imported as modules by the components that use them and travel with the UI as static web assets. One is named by no razor, C# or JS file: `offline.js` is loaded by the static `wwwroot/offline.html` and the service worker, outside the component tree. `feed-search-reveal.js` was named nowhere at all and is deleted in this change.

## Limits of a text scan

- Nothing is compiled. A type injected through a base class, a constructor of a non-razor class, or `@inherits` is not seen; `[Inject]` is read only where the property is declared on one line.
- Group (a) is an upper bound. A type declared in Web and not named `*Client` can still read data (`IAccountIdentityReader`, `IHelpCatalogue`); the query does not follow its implementation.
- The platform list is judgement, written in the script where it can be disputed. A new platform type that is not on it is counted as platform only when no file declares it, and otherwise as (a) or (c) by where it is declared.
- Module types in a signature are matched by name. Two types with the same name in two modules are both counted; a name that exists in Web is treated as Web.
- JS files are classified by how a razor or C# file names them, not by whether the file is still reached at run time.

## Moved so far (row 1.6, #11830)

`src/Web/FlowOS.Web.UI` holds `wwwroot/css` (served at `/css/…`, `StaticWebAssetBasePath` `/`) and 28 components that name nothing the host declares, with their scoped CSS and the six plain types they use (`FlowDataGridColumn`, `FlowFeedTab`, `FlowIconState`, `FlowWordmarkSize`, `LiveRevalidation`, `FormFieldRegistry`): `Components/Shared` (`Flow*` primitives, `AuthSubmit`, `PlatformCard`, `PlatformSplit`, `ResetLink`, `AccentKeyFill`, `SpaceAlarmBanner`, `ClientsStats`, `AfterNavigation`), `Components/Layout` (`ReadingLayout`, `EmbedLayout`), `Components/Brand`, and three leaves under `Pages`. `RootNamespace` is `FlowOS.Web`, so no namespace and no `@using` changed. The host's `Routes.razor` and `MapRazorComponents` are given the library's assembly. `Routes.razor`, `MainLayout` and every page stay in the host until their clients move to Contracts (row 1.7): a text scan found no page that names nothing the host declares.

The architecture and component tests that read «every razor file / stylesheet of the Web» go through `WebSources`, which reads both projects and reports a path relative to the project it lives in; a test that names one moved file by path points at the library.

Row 1.7, layer 2 of 8 (#11831): the Shared and Layout components that need no client moved too — 36 `Components/Shared` components (the sheet, segmented, upload, time and picker families, `ActionRow`, `FlowButton`), the `Account`, `Document` and `Error` layouts, the dock, sheet-host and notice state, the JS-module helpers and `NameInitials`. `AssetVersion` is split: the library holds the value, the host's `AssetVersionStamp` computes it from the web root. The rest of Shared and Layout injects a client or names a host type and follows its client. The library's stylesheet bundle is imported before the host's, so a host `::deep` rule of equal specificity now wins over a moved component's own rule.

Layer 3 of 8 (#11831): from Account, three pages moved (`/account/register`, `/me/account`, the Facebook sign-up form) with the parts they share with other account pages (`AuthDock`, `AuthLangTheme`, `AssistRow`, `CheckMail`, `ExpiredLink`) and the facet routes. The other account pages stay in the host: they inject server services (data protection, Identity options, the Telegram bot options, host services) or a client that has no contract yet, or declare the host's `MainLayout`.

Layer 4 of 9 (#11831): from Public, only what moves without server services: the `/discover` redirect page, the studio page sheets (frame, about, conditions, halls, pages, plans, schedule, teachers) with their client interfaces and DTOs in `FlowOS.Web.Contracts`, the content and legal document pages, and the shared components and helpers they use (`FlowAvatar`, `CatalogueMoreLine`, `PublicPageMeta`, `Nebula`, JSON-LD schemas). Two splits were needed: `StudioBusinessFacts` reads its repositories in the host's `StudioBusinessFactsReader`, and the Ukrainian plural forms are `UkrainianPlurals` in the library. The library now references HtmlSanitizer and Markdig. `LandingLayout` with the pages that declare it, and the booking pages, wait for their clients and are a later layer (9 layers in all).

Layer 5 of 9 (#11831): from Student, ten pages moved: the redirects and the simple pages (`/me/bookings`, `/me/history`, `/me/membership`, `/me/profile`, `/me/settings/profile`, `/me/event/{SlotId}`, the reflection and close redirects) and the two list pages «Мої абонементи» and «Мої плани». For the last two, `IStudentMembershipsClient` with its views and `IEnrollmentClient` with `StudentEnrollmentSummary` went to `FlowOS.Web.Contracts`, `MyPlansRows` and `FlowClaimTypes` to the library, and the group id the plans page links to is `FeedGroupIds.Enrollments` (the host's `FeedGroupPolicy.EnrollmentsId` is that value). The `@layout MainLayout` lines are dropped: `Routes.razor` sets it as the default layout. Staying in the host, each waiting for the clients or services it injects: payments, seek requests, disciplines, teachers and the feed.

Layer 6 of 9 (#11831): the small areas that need no server service moved: the error pages (`/error/403`, `/error/404`, `/error/500`), the help article, its frame and screenshot figure, «Що нового», `/onboarding/host` and the terminal return page (`/payments/mono-terminal/return/{PaymentId}`). Client interfaces and views went to `FlowOS.Web.Contracts`: `IErrorPageIdentityClient` with `SignedInIdentity`, `IHelpCatalogue`, `IHelpShotCatalogue`, `HelpArticle` and `HelpShotManifest` (the E2E project links the last two from their new path), `IChangelogSource`, `IWhatsNewViewClient` and the changelog models, `ITerminalReturnClient` with `TerminalReturnView`, `IClientPermissionCheck`, `IRequestContext`, `AuthorizationPolicies`, `ErrorReference`, `DomainAction` and `ReleaseAudienceMapping`; the implementations stay in the host. `HelpFormat`, `HelpTelemetry`, the settings route table and tree, `SettingsBackLink` and `CatalogueHelpLine` went to the library. One change that is not a move: the tenant-claim read of the endpoint class `TenantIntegrationAdminEndpoints.TryGetTenantId` is now `TenantIdClaim.TryGet` in Contracts, and the endpoint method calls it, so the return page does not need the endpoint class. `NewSpacePage` and `PractitionerProfilePage` stay in the host (they need the premises wizard and `IStudioSettingsClient`).

Layer 7 of 9 (#11831): the messages area moved: `/me/messages` with its three routes, the legacy conversation redirect, the inbox list and conversation, the team-chat pane, the new-chat picker, the quotes of a class and a teacher, the event detail panel and `TemplatesPanel`. Client interfaces and DTOs went to `FlowOS.Web.Contracts`: `IConversationsClient`, `ITeamChatClient`, `ITeamChatSettingsClient`, `IUserTemplatesClient` with their records and enums, the card records (`ClassCard`, `MessageCard`, `TeacherCard`, `ConversationContextRef`) and `IDraftStore`; the implementations, `ClassCardAccess` and `TeacherCardAccess` stay in the host. `ShellActionsState`, `LiveComponentBase`, `CircuitLiveSignals`, `NotificationReadSignal`, `ChatSearchSession`, `DisciplineDisplayName`, `ConversationAvatarTone` and `TemplateDraft` went to the library. Not moves: `ConversationCardKinds` (Contracts) holds the two card kinds the pages compare against, and the host's `ClassKind` and `TeacherKind` take their values from it; the class quote links to `/me/event/{id}` itself instead of calling `NotificationTarget.ForEvent`, which stays in the host with the notification handlers it names. `NotificationsPage` stays in the host: it renders `ActionItemSheetHost`, whose sheets need Payments, Practitioner and Scheduling clients that no layer has moved yet.

Layer 8 of 9 (#11831): the developer console moved: `/developer` and `/developer/apps/{id}` (`DeveloperPage`, `DeveloperSheet`, `DeveloperScopes`, `DeveloperSheetKind`), with `IDeveloperConsoleClient` going to `FlowOS.Web.Contracts` and its implementation staying in the host. `ConsentPage` stays: it sits in the host `ConsentLayout` and injects `ConsentClient`, a class with logic. The rest of the host pages, 33 of Platform included, are blocked by the host layouts they name (`MainLayout`, `LandingLayout`, `PlatformLayout`, `PractitionerGateLayout`, `AdminDisciplineGateLayout`, `ConsentLayout`): a library page cannot name a host layout, so those layouts and what they render are the next piece of work, not a move of pages.

Layer 9 of N (#11831): `LandingLayout` and the pages that need nothing from the host move: `ConversionFormPage` (`/bring-flowos`), `FeedbackPage`, `PartnersPage` with `PartnersCopy`, `PricingPage`, and `PublicBackButton`. The layout read `IConfiguration`, `IOptions<PlatformBillingOptions>` (an Infrastructure type) and `IOptions<PublicSocialLinksOptions>`; it now injects `IPublicChromeSettings` (Contracts, `Presentation`), a small record the host fills from those three sources in `PublicChromeSettingsProvider`, so the footer shows the same things under the same conditions. `PricingCatalogueOptions` went to Contracts; its validator stays in the host. The public pages that inject clients, caches or module handlers stay: `Home`, `ClassCatalogue`, the directory and profile pages, the studio pages, `Booking` and `VenuelessBooking`. The next layers are the gate layouts (`Practitioner`, `AdminDiscipline`, `Platform`), then `MainLayout`.

Layer 10 of N (#11831): the leaves of the shell that `MainLayout` renders and that need nothing from the host move: `FlowAccountMenu`, `FlowHelpKey` with `HelpSheetState`, `InboxLiveRefresh`, `PushSubscriptionKeeper`, `PushAskHost` with `PushAskSheet`, `PushHowToSheet` and `PushAskPrompt`, `TeacherWelcomeToast` with `TeacherWelcome`, and `ShellGateState`. `IPushAskDeviceState` and `PushAskDeviceReading` go to Contracts (the implementation stays in the host). No non-move change. `FlowDock` and `FlowRail` stay: both render `LauncherSheet` (879 lines, twelve host clients) and `FlowDock` needs `FeedGroupPolicy`; they move with it. What blocks `MainLayout` itself is listed in the layer-11 plan: narrow seams for the account, billing and unread reads, the first-run nudge and the Telegram availability flag, and the host-only children `LauncherSheet`, `HelpSheet`, `InstallPrompt`, `EventSoundListener` and `ProposeSessionSheet`.

Layer 11 of N (#11831): `ProposeSessionSheet` («Запропонувати заняття») moves with `ProposeSessionState`, `ProposePrefill` and the three fields it draws: `FlowDateTimeField`, `RequestNoteField`, `WhenChips`; `SeekFormState` (internal, next to `SeekTargetKind`) goes with `WhenChips`. `IProposeSessionClient` with `ProposeTeacher`, `ProposeSpace`, `ProposeChoices`, `ProposePlace`, and `ISessionInterestClient` with `SessionInterestInboxRow` split from their host files into Contracts (`Relationships`); both implementations stay in the host. The sheet calls `UkrainianPlurals` (library) instead of `ProfileMetaFormatter`, which stays in the host because `ProfileHeroDto` drags the feed item types. The sheet needed only two clients that were already pure interfaces, so it moved instead of waiting behind a slot in `MainLayout`; the slot stays the way for the host-only children that remain (`LauncherSheet`, `HelpSheet`, `InstallPrompt`, `EventSoundListener`).

Layer 12 of N (#11831): the «Меню» launcher and the two bars that raise it move: `LauncherSheet` with `LauncherDestinations`, `LauncherAccountTiles`, `LauncherMenuCache`, `MenuSearch` (with `CrossFeedSearch`, `FeedFilter`, `FeedWindowPolicy`, `FeedPeriod`), `MenuPlaces`, `MenuTileRules`, `FeedGroupPolicy` with `FeedGroupDescriptor`, `FlowDock`, `FlowRail`, `ActiveFacetRoles`, `ShellSpaceNameState`, `AccountSurface`, `StepTimings`, `MenuTelemetry` and `SettingsDeepLinks`. To Contracts, interfaces and models only, implementations stay in the host: `IActiveFeedStore`, `IAccountIdentityReader`, `ISpaceAccessClient`, `IPractitionerClient`, `IStudioSettingsClient`, `IMenuFactsReader`, `IStudentProfileChecklistClient`, `ITeacherVisibilityClient` and the records, enums and checklists they return or take (`FeedGroup`, `FeedRole`, `MenuFacts`, the feed item interfaces and marks, `StudentProfileChecklist`, `SpaceVisibilityChecklist`, `TeacherVisibilityChecklist`, `FirstTouchSources`, `ProfileReminders`). Two non-move edits, both so that a contract type need not name a library type: the three settings category ids a checklist links to now live in `SettingsCategoryIds` (Contracts) and `SettingsTree` takes its constants from them, and the crawler window of public classes (`PublicClassWindow`) is read by both `JsonLdSchemas` and the visibility checklist from one place. `LauncherSheet` named `StudioSettingsBody.VisibilityOpen`, which is `ProfileReminders.OpenVisibility`; it now names that directly. Three architecture and component guards that scan an assembly now name the host assembly through `SlotFeedItem`, and `MeetingLinkLeakGuardTests` scans host, Contracts and library together so no moved type leaves its scan.

Layer 13 of N (#11831): three more children of `MainLayout` move: `HelpSheet` (the sheet «Довідка»), `InstallPrompt` and `EventSoundListener`, with `EventSoundRules`. The last two each took a whole host client from DI for one question, so each gets a narrow interface in Contracts and a host adapter over the client that was injected before: `IInstallPromptSignals.HasBookedAsync` (adapter over `IStudentBookingClient`) and `IEventSoundQuietHours.IsQuietAsync` (adapter over `INotificationsAdminClient`, which now holds the quiet-hours window rule that was in the component). Behaviour unchanged. `HelpSheet` needed no seam: its catalogue and state were already in Contracts and the library.

Layer 14 of N (#11831): `MainLayout`, the shell itself, moves, with the narrow seams it needed. Five interfaces in Contracts (`Shell`), each with a host adapter that holds what the layout did before, unchanged: `IShellAccountReader` (display name, public profile address, confirmed e-mail only when there is no name, avatar; over `IPractitionerClient`, `IStudentClient`, `IAccountIdentityReader`, `IPersonAvatarClient`), `IShellUnreadClient` (the bell and message counts, each read in its own try so one failure keeps the other's number, and the mark-read; over `IPersonalNotificationsClient` and `IConversationsClient`), `IShellBillingSignals` (does the space's or the teacher's own subscription grant Pro; over `ISubscriptionBillingClient`), `IShellHostSettings` (is phone verification available; over `IPlatformTelegramVerificationClient`) and `IFirstRunNudges` (implemented by the existing `FirstRunNudgeService`). `AppFacet` with `FacetOption`, `FacetActivation` and `PlatformLink` moves to Contracts whole, so `IFirstRunNudges` keeps its typed facet instead of a string. The two plan-comparison routes live in `PlanComparisonRoutes` (Contracts); `RoleBasedFeedAssistProvider.Routes.PlanComparison` and `PlanComparisonBody` read from it. The gate layouts (`PractitionerGateLayout`, `AdminDisciplineGateLayout`, `PlatformLayout`) stay in the host for the last layer and keep `@layout MainLayout` by the same namespace.

Layer 15 of N (#11831): the three frames that sit inside `MainLayout` move: `PractitionerGateLayout`, `AdminDisciplineGateLayout` and `PlatformLayout` with `PlatformTree` (and their css). They needed no new seam: the two gate states (`PractitionerGateState`, `AdminDisciplineGateState`) only use clients already in Contracts, so they moved too, from `internal` to `public` so the host can still register them and pages can still call `MarkCleared`; `PlatformAdminGate` (the interface and its one implementation, over `IClientPermissionCheck`) moved to the library unchanged. `IPlatformWorkQueueClient` and `PlatformQueueCount` were cut out of `PlatformWorkQueueClient.cs` into Contracts (namespace kept) because `PlatformTree` reads the four queue counts; the implementation, which resolves module handlers from a child scope, stays in the host. `ConsentLayout` does not chain to `MainLayout` and is left for the closing layer.

Layer 16 of N (#11831): every file of `Components/Shared` and `Components/Pages` that compiles in the library with no new type moves (112 components and pages and their css, 217 files). Found by a measurement, not by reading: all of both folders were moved in a scratch branch, `FlowOS.Web.UI` was built strict and `--no-incremental`, each file that failed was moved back, and the build was repeated until it was clean (four rounds). The six `_Imports.razor` files of the page folders (`@layout`, `@attribute [Authorize(...)]`) are copied, not moved: the pages that stay in the host keep their gate. What stays, 283 files at the start of the measurement, stays because it names a type that lives in the host: row and view models declared beside their clients (`EventWizardModel`, `ClassRosterRow`, `ActionItemRow`, `PersonRowDto`, `SubscriptionLedgerRow`, `MySeekRequestRow`, `ClassCatalogueRow`, `MyRequestRow`, `TeacherInviteRow`, `StudentPaymentRowDto`, `ConversionLeadQueueRow` and about fifty more), the clients themselves (`IHostPaymentClient`, `IStudioInstructorClient`, `IShopAdminClient`, `ICrmAdminClient`, `IRentalTermsClient`, `IMembershipAdminClient`, `ICollaborationClient`, …), and module namespaces a component reads directly. Each of those is a move into `FlowOS.Web.Contracts` first (the split pattern of layers 12 to 14), then the files that use it follow.

Layer 17 of N (#11831): the first layer that moves types out of the host to open files, not only files. For the Scheduling area the row and view models of the event wizard (`EventWizardModel` with its enums stays in `FlowOS.Web.UI/Scheduling`, `WizardPart`, `WizardChoice`, `WizardRental`, `LeaderDisciplineList`, `GoogleMeetChoice`, `LowAttendanceMode`, `MyRequestRow`, `MyRequestKind`, `LeaseClassDto`, `HallBusySpan`) went to `FlowOS.Web.Contracts`, and the clients the wizard sheets inject were cut in two: the interface and its DTOs to Contracts, the implementation stays in the host (`IClassDefaultsClient`, `IOnlineWeekQuotaClient`, `IHostingRequestClient`, `IScheduleAdminClient`, `IStudioInstructorClient`, `IMovedClassClient`, `ISlotPlaceClient`, `IZoomClient`, `IGoogleMeetClient`, `IVenuelessBookingClient`, `IPersonAvatarClient`, `IPaymentProviderConnectionsClient`, `IHostLeaseClient`, `IStudentClient`). The tariff route both wizard sessions read became `WizardRoutes.Tariff` in Contracts. The files that were then free moved (the same measurement as layer 16, five rounds); they are listed in the PR. Unchanged from layer 16: the pages that still name a type declared in the host stay, and the six `_Imports.razor` copies keep their `[Authorize]` and `@layout`.

Layer 18 of N (#11831): the second layer that moves types to open files. The interface and the DTOs beside it of 22 more clients went to `FlowOS.Web.Contracts` (the implementations stay in the host): the host payment, membership admin, shop admin, CRM admin, collaboration, rental terms, follow, subscription billing and admin, learning path and plan start, shop order checkout, people, host calendar, rent charge, content admin and platform content admin, space teacher seek, teacher rental cancel, teacher gift sales, teacher membership plans, discover, my teachers, substitution, space halls, notifications admin, studio apps, space overview and space demand clients, with the small models they name (`ClientCardModel`, `RentUseSummary`, `PaymentSubjectLink`, `HostSettleRefund`, `RentalCancellationClassChoice`, `ContentBlockEditorItem`, `PeopleModels`, `GiftPurchaseFields`, `MembershipExtended`, `OverviewPeriod`, `SpaceOverview`). What did not move, and why: a client or model whose file also holds logic or names a type of the host that is not a plain model (`EventDetailClient`, `ActionItemsClient`, `ProfileReminderClient`, `CreditFeedItem`, `LeaderInviteRules`, the class catalogue, `PlatformWeekClient`, `PrivacyRequestClient`, `BookingPersonalLinkClient`, `UsableMembershipLookup`) stays until its logic has a home. The files this freed (about 30 components and pages, found by the same measurement as layer 16) moved to `FlowOS.Web.UI`.

Layer 19 of N (#11831): the same split as layers 17 and 18, now for the clients that block exactly one file each. The interfaces (with their DTOs) of 33 more clients and 10 plain models went to `FlowOS.Web.Contracts` (implementations stay in the host): the platform admin family (users, studios, practitioners, roles, feedback, conversion leads, operator audit, support inbox), privacy request and its admin, the public demand and hall-seek clients, booking admin and widget settings, class and leader invitations, teacher gift and activation, membership purchase, usage and extension, student payment history, contact ask, answer and offer, reward rules, legal documents, public calendar feed and calendar nearby, and the small models they name. Three files tried and put back because they hold logic or name a UI type (`ClientFeedItem`, `DebtFeedItem`, `CollaborationRequestFeedItem`, plus `MembershipExtensionPaymentClient`, which names `QrCodeSvg`). The components and pages this freed (21 `.razor`/`.cs` files with their css) moved to `FlowOS.Web.UI`.

Layer 20 of N (#11831): the first layer that moves logic, not only declarations. Helpers that need no host service went to `FlowOS.Web.UI` with the files that use them: `PlatformRoleGate`, `ServerFieldErrors`, `ClassRowPolicy`, `VerifiedEmailAddress`, `SessionRequestComposer`, `VisitorClock`, `AnalyticsRoutes`, `IViewportProbe`, `SettingsGroupView`/`SettingsRowView`, `PublicSocialLinksOptions`, `SocialLinkChange`, `DemandLeadRule`, `SeekKeyState`, `ClientFeedItem` with its two summaries, and the class catalogue's plain types (`ClassCatalogueTarget`, `Placement`, `Supply`, `Thresholds`, `Peek*`, `PageContent`, `Text`, `Filter`). The interface and DTOs of `PublicStudioDirectoryClient` went to Contracts. Left in the host because they need AspNetCore, a scope factory or a module handler: `QrCodeSvg`, `LinkVerdict`, `SignInProviderAvailability`, `AccountLockMessageComposer`, `SupportContactResolver`, `ClassCatalogueClient`/`Resolver`/`Peers`, `PublicPageIndexing`, `UsableMembershipLookup`, `DebtFeedItem`, `CreditFeedItem`, `CollaborationRequestFeedItem`, `PaymentsWeek`, `OverviewFormatter`, `DemandGroup`, the rent ledger items.

Layer 21 of N (#11831): the formatters and rules that the money, demand, collaboration and overview feed items name moved to `FlowOS.Web.UI` together with them: `AdminText`, `AdminMoneyDisplay`, `PaymentDescriptionFormatter`, `CreditStateFormatter`, `DebtStateFormatter`, `OwningStudioLabel`, `CollaborationRequestFormatter`, `DemandFormatter`, `SessionInterestFormatter`, `PublicDemandRules`, `SpaceOverviewCalculator`, and the feed items and helpers `CreditFeedItem`, `DebtFeedItem`, `CollaborationRequestFeedItem`, `DemandGroup`, `SessionInterestFeedItem`, `PaymentsWeek`, `OverviewFormatter`, `QrCodeSvg` (the library now references the QR package itself), `GeoSuggestion`/`GeoSuggestionCache`, `Guide`, `FindFreeHalls`, `BookingPaymentFlow`, `PremisesWizardSession`, `PublicBookingPhoneStanding`, `PublicBookingCircuitClientIp`, `ClassCatalogueDates`, `StudioHomeBeneathCache`, `RecipientRecommendation`. Still in the host because they name host-only types: `NotificationLabelResolver` (every notification handler), `LinkVerdict`, `PublicBookingPhoneStandingRateLimiter`, `PhotonGeoSuggestionProvider`, the class catalogue client and resolver.

Layer 22 of N (#11831): the big client of the event page moved its contract. `IEventDetailClient` with its view model, outcomes and payment state went to `FlowOS.Web.Contracts` (the 1.8k-line implementation stays in the host), together with the types it names: `BookingPayFlow` and the payment-flow resolver, `OnlineJoinResult`, `OnlineJoinState`, `OnlineRoomView`, `TrialEligibility`, `MembershipVisitsLeft`, `PractitionerCalendarConflictDto`, `StudioCalendarConflictDto`. The same step took the interfaces of `ActionItemsClient`, `ProfileReminderClient`, `SpaceAlarmClient`, `StudentWaitlistClient`, `FeedReadState` and `ContactAskClient`, with `ActionItemSheetKind`, `SettingsPlace`, `SettingsTree` and `FacetRoutes`. `PosterSheetText`, `TeacherSaleFeedItem`, `MembershipFeedItem`, `TeacherGiftSaleFeedItem`, `SeekFormTarget`, `SeekDisciplineChip` and `PractitionerDiscoveryFeedSource` went to `FlowOS.Web.UI`. The splitter now ends a one-line enum or record at its own line; before, it ran on to the next `;` and copied the neighbours.

Layer 23 of N (#11831): the interfaces (with the DTOs beside them) of 51 more clients went to `FlowOS.Web.Contracts` in one pass by the same splitter, the implementations staying in the host: account (passkey prompt, personal info, sign-in provider availability), admin (Google business import, integrations), booking (student note, own class payment, platform consent, reschedule, student booking, studio public link, transfer proposal, waitlist), CRM (card facts, note access, visits), conversations, embed, leasing (rent hall), memberships, messenger and Instagram, notifications, payments (limit reminder, admin, practitioner rules, student methods, tenant settings), practitioner (booking policy, trust ledger, past class), relationships (followed practitioners, teacher seek inbox, teacher-student edge and invitation), scheduling (practitioner schedule, taught disciplines), student contact clients, Telegram. An interface that did not compile in Contracts because it names a host type was put back (24 of 83 candidates), and so was every client whose interface is `internal`. Eight components and pages that this freed moved to `FlowOS.Web.UI`: `ClientMergeSheet`, `OwnClassPayStep`, `PasskeyPrompt`, `TransferProposalSheet`, `WalkInUnmarkedSheet`, `AdminDisciplinesSettingsBody`, `PaymentsCashAndRefundGroup`, `StoredPaymentMethodsBody`. The host still holds 233 component and page files; the census after this layer lists 83 blocked files, held mostly by clients with an `internal` interface, by `ClassCatalogue*`, `PlatformWeekClient`, `BookingPersonalLinkClient` and feed items that name notification or payment handlers.

### Where the move of the components stands at the end of #11831 (layer 24)

Measured on `main` after layer 23 (c25f0808): `FlowOS.Web.UI` holds 368 `.razor` files, the host `Components` folder 230 `.razor` and 3 `.cs` (`JsViewportProbe`, `ListCaption`, `ComponentsWebExtensions`), among them 110 `Shared` files (32 of them the settings bodies of `Shared/Settings`) and 117 pages (Public 25, Practitioner 25, Platform 21, Admin 13, Scheduling 11, Account 8, Student 5, Settings 2, 7 at the root of `Pages`); 3 more `.razor` sit outside both folders. The method: move every file of `Components/Shared` and `Components/Pages` into the library, build it strict and `--no-incremental`, and put back the files that do not compile and, repeatedly, those that use them.

The blocked set is the closure of **83 root files** that do not compile in the library: 58 name only host types that are missing (`CS0246`/`CS0103`), 25 also name a host namespace (`FlowOS.Web.Booking` 26 mentions, `Attendance` 25, `SEO`, `Geo`, `Scheduling`, `Practitioner`, `Feed`) or `IConfiguration`. The other 147 files are held only because they use one of those 83. The types that block most, with the number of files naming each: `ClassRosterRow` 26, `MySeekRequestRow` 20, `PaymentFeedItem` 13, `FeedEventItemDto` 13, `OperabilitySection<>` 11, `ClassCatalogueFilter` 10, `GiftDetails` 9, `RosterRowDto` 8, `ClassCatalogueResolution` 8, `UndeliveredRowView` 7, `PlatformProvider` 7, `MetricSection<>` 7, `PractitionerFeedItemDto` 6, `PlatformProviderView` 6, `ClassCatalogueTimes` 6, `CheckoutableOccurrenceDto` 6, `TeacherSaleFeedItem` 5, `TeacherOverview` 5.

Why these stay, by kind: (1) a client or row model whose interface is `internal` in the host (`ISeekFormClient`, `PublicDemandClient`, `PublicTeacherSeekClient`, `SpaceSessionRequestClient`, `MySeekRequestsClient`): publishing it is a change of visibility, not a move; (2) `ClassCatalogue*`, `PlatformWeekClient`, `MetricsAdminClient`, `BookingPersonalLinkClient` (data protection), `UsableMembershipLookup`, `NotificationLabelResolver`, `LinkVerdict`, `PhotonGeoSuggestionProvider`: logic that needs a host service or a notification or payment handler, which ADR-0033 keeps out of the library; (3) feed items and row models of the roster, payments and rent that are declared inside such a file. None of the three is a move: each needs a decision about the type (publish, split the logic from the model, or give the logic a home) and its own review. This list is the ratchet for task 1.8: the architecture tests may let a file leave it and never join it.

### The line is held by a test (net11 1.8, #11832)

`UiLibraryBoundaryGuardTests` (`tests/Architecture/FlowOS.Tests.Architecture/Web/`) reads `FlowOS.Web.UI` and `FlowOS.Web.Contracts` and fails on a project reference to a module's `Infrastructure` or to `FlowOS.Web.csproj`, a package reference to Npgsql or EF Core, and a non-comment line in a `.cs` or `.razor` file that names `HttpContext`, `Microsoft.AspNetCore.Http`, `Npgsql`, `Microsoft.EntityFrameworkCore` or `.Infrastructure`. What is still there is named in `Baselines/ui-rcl-boundary.txt`, and the list only shrinks: a new finding fails, and so does a line whose finding is gone. Measured at 1.8: three lines, the library's `FrameworkReference Microsoft.AspNetCore.App` and two uses of `PathString`. **Retired in 3.4 (#11869): the baseline is empty.** The library no longer references the ASP.NET shared framework, which has no runtime pack on Android: it takes `Microsoft.AspNetCore.Components.Web`, `Components.Authorization`, `Extensions.Localization`, `Extensions.Caching.Memory`, `AspNetCore.WebUtilities` and `AspNetCore.DataProtection.Extensions` as packages, and `AnalyticsRoutes.KindOf` / `IsMarketing` take a plain string (the host passes `Request.Path.Value`). `HttpContext` itself is not used in the library; in the host's `Components/` only `App.razor` reads it, and it stays there as the host's document shell.

## The shell's platform services (net11 3.5, #11870)

`IClientStorage`, `ClientCookieOptions` and `IThemePreference` moved to `FlowOS.Web.Contracts` (namespace `FlowOS.Web.PlatformServices` unchanged; the web implementations stay in the host), beside `IRequestContext`. The shell (`src/App/FlowOS.App`) implements them over the device:

| Seam | Web | Shell |
|---|---|---|
| `IRequestContext` | the HTTP request of the page | `ShellRequestContext`: `HasRequest` false, no headers, no query; `GetCookie` reads the cookie jar |
| `IClientStorage` | sealed HttpOnly cookie | the same `ShellRequestContext`, writing `ShellCookieJar` over `Preferences` (MaxAge kept as an expiry; Path means nothing, the shell is one origin). `SecureStorage` has no synchronous API, so it cannot sit behind `TrySet`: a token goes there in 3.6 |
| `IThemePreference` | the echoed theme cookie | `ShellThemePreference`: the theme the person chose in the card «я» (`ShellThemeChoice` over the cookie jar), the system theme until they choose |
| share (`share.js`, web-only module) | `navigator.share`, clipboard | `wwwroot/js/share.js` of the shell, same exports (`ui-js-web-only-contract.txt`), calling `ShellShare` (system share sheet, clipboard as the fallback) |
| external navigation | the browser | `MainPage.UrlLoading`: the app's own origin stays, the product's own host is routed inside the app, anything else opens in the system browser |
| deep link | the URL | `ShellDeepLink`: an https link of the product's host only (ADR-0032, no custom scheme), an Android intent filter with `autoVerify`, delivered through `ShellLinks` and `MainPage.NavigateAsync` |

There was never an `IExternalNavigator`, `IShareService` or `IPushRegistration` interface: 1.3 and 1.4 held share as a seam by file name, and the system browser is the web view's own strategy. The MAUI-free files of the shell (`ShellCookieJar`, `ShellRequestContext`, `ShellDeepLink`) are compiled into `tests/Unit/FlowOS.Tests.Unit.App`, because the app itself builds only with SDK 11 and the Android workload. **Not shown:** that the share sheet, the system browser and the app link work on a device; the app link also needs `/.well-known/assetlinks.json` on the host with the signing certificate's fingerprint, which waits for the signing decision (В5).

## The language and the culture in the shell (net11 Л3, #11853)

- **Language.** The shell's language is the person's saved choice, else Ukrainian (`ShellCulture`, kept in `Preferences`): the web ignores the device's language on purpose (#2909, English is a choice) and the app follows it. Only `en` and `uk` are kept: a value the resource sets cannot answer in is neither stored nor read.
- **Switching.** `FlowLanguageSwitcher` and the language row of `AppearanceSettingsBody` are forms that post to `/culture/set` on the web; the shell has no such endpoint. A host that registers `ILanguageSwitch` (Contracts, `FlowOS.Web.Shell`) gets the choice on the spot: the button's click calls it and the form's post is cancelled (`@onclick:preventDefault`), the web registers nothing and its markup, form and post are as before (tests: `LanguageSwitchInPlaceTests`). The shell's switch keeps the choice, puts it in force and loads the root again (`ShellRoot` → `MainPage` → `NavigationManager.Refresh(forceReload: true)`), because the components read the language when they are built. `<html lang>` follows it (`wwwroot/js/shell-page.js`).
- **Dates and numbers.** `CurrentCulture` is the device's own, `CurrentUICulture` is the language: they differ in the shell, and in the web they are the same. The library formats with `CurrentUICulture` in the places it names one (`DeveloperPage`, `HelpArticleView`, `PremisesHoursPicker`), so a date there reads in the app's language, not the device's; the time zone is `StudioTime`'s in both and comes from neither culture.
- **Images.** No image is chosen through a Razor resource: no `.resx` value names an image file, and `docs/ui` and `docs/architecture` name no localized image (checked 2026-12-22).
- **Not shown:** that the reload keeps the person on the same page and that the choice survives a cold start on a device; the unit tests cover the choice and the culture, not the web view.

## The first screen of the app: the upcoming bookings (net11 3.9a, #13817)

- **What moved to the library.** `FlowClassRow`, `FlowDayHead` (cut out of `FeedPage`) and the rules they read (`ClassRowStateText`, `FeedDayMarkerRule`, `FeedEventItemDto`, `FeedEyebrowPolicy`, `StudentOwnPayRow`, `StudentBookingRow`). `FeedPage` draws the same rows and day heads from there.
- **The screen.** `UpcomingBookings` (library) reads `IStudentBookingClient` and knows no host; the app's `/me/feed` gives it the person and answers a spent session by signing out. It reads the network each time: nothing is kept for offline. The keys of the board that lead to screens the app does not have are not drawn. A row opens the booked class (next section) when the host takes `OnOpen`.
- **The payment state** comes with the booking: `GET /api/me/bookings` carries an additive `payment` (mark, sum due, pay-by moment, on-site only).
- **A launch with no answer from the server** is not «signed out»: `ShellSession.RestoreUnanswered` keeps the tokens and the start page offers the retry instead of the sign-in.
- **Time zone.** Android 10 does not know `Europe/Kyiv`; `StudioTime` falls back to the former name `Europe/Kiev`.
- **Theme.** The page follows the phone's theme (`shell-page.js`, `setTheme`), at the start and when it changes while the app is open.

## The second screen: a booked class and its cancellation (net11 3.9b, #13825)

- **What moved to the library.** `EventStudentView` (the sheet's body) and the words that were in `EventDetail`: `BookedClassText` reads one record, `BookedClassDto`, and `BookedClassFacts` fills it from the event detail. The web's sheet and the app's draw the same view with the same words; the web's markup did not change.
- **The facts.** `IBookedClassClient` answers the person's own booking of a class or nothing. The server's own implementation reads the same clients as `EventDetail`; the app's is `GET /api/me/classes/{slotId}/booking`, 404 for a class the caller holds no booking of. The cancellation is the existing `DELETE /api/me/bookings/{bookingId}`.
- **The sheet.** `BookedClass` (library) is the app's host of that view, with its loading, not-found and error states, the key that opens the confirmation step and the step itself. A link `/me/event/{SlotId}` becomes `/me/feed?event={SlotId}` in `ShellDeepLink`, before the router: the library's page of that address is drawn in the web's `MainLayout`, whose services the app does not have; the sheet lies over the list; the phone's «back» closes it.
- **A link at a cold start.** `ShellLinks` keeps the link until the launch knows who the person is and the router is drawn (`SetRouterReady`, from `Routes`); the push token is asked for behind the person (`ShellSession.RegisterPushAsync`), so neither the first screen nor the link waits for it.
- **The dates of a series.** «Усі дати ›» and the dates are `SeriesDatesList` (library), drawn by both hosts. They come with the class (`seriesDates` of both reads), behind the flag of the site (`Release.Relationships.Seek`). A date opens in the same sheet and takes the place of the class in the history (#14117).
- **Not in the app.** A copy for offline: its key is not drawn. Paying opens the site at the choice of the way to pay for that booking (`/me/feed?event=…&pay={booking}`, #14114). Writing, moving and the note came later (#14101, below).
- **Scripts.** The confirmation step, the sheet's focus and its swipe import three host scripts by name; the app links those files from the web host, as it does the fonts.

## The card «я» behind the avatar (net11 3.9d, #13842)

- **What moved.** `PersonCard` is cut from `LauncherSheet` unchanged in markup: the photo or the initial, the role word, the name or «Вкажіть ім'я», the public link or the e-mail, the keys and the sign-out. The web draws it in the «Меню» panel, the app in `PersonSheet` (library), a sheet of its own at `/me/feed?menu=me`. The darker tone of the card without a photo is drawn from 1024px only, as on the boards.
- **The facts.** `IPersonFactsReader` answers `PersonFacts`; the server's implementation reads the person of the principal, the app's is `GET /api/me/person`, which takes no id. `ShellPerson` holds the last answer and reads it again when the app comes back to the front, so a name given in the browser is on the card on return.
- **Pages the app does not have.** Notifications, settings, the name and the public page open in the browser.
- **Theme and language.** `wwwroot/js/theme.js` of the shell answers the same `flowosTheme` calls as the host's and hands the choice to `ShellThemePreference`, which also sets the native theme (the system bars). The language is applied to the whole page by a reload; the culture is set synchronously on the UI thread, because a culture set inside asynchronous code is undone when that code returns.
- **Sign-out** is the card's key only; the build page has none. It does not wait for the push service (#13834).
- **A photo that does not load.** The app links the host's `photo-fallback.js`, so the initials stand in its place as on the web.

## «Події» behind the bell (net11 3.9e, #13850)

- **What moved.** `EventRow` (one row with its mark, words, pill and delivery lines) and `EventDays` (the days and the swipe keys) are cut from `NotificationsPage`, unchanged in markup; `FlowHeadLink` is the round key of the header with its count, cut from `MainLayout`. The web's page and the app's list draw the same three. The one difference: the change of colour on hover of that key takes the shared token (`--dur-hover`, 120 ms) in place of a literal 150 ms.
- **The words are the server's.** `MyEventRows` (host) turns a notification or an action item into a `MyEvent` with its texts ready: the resources, the deadlines and the delivery verdicts behind them stay in one place, and the app holds none of them.
- **The client.** `IMyEventsClient` answers the list, the number of new ones, and takes «read all», «read» and «hide». The app's is `/api/me/events*`. Every route takes the person from the token; an event of another person is left as it was and answered like one's own (204).
- **The language.** The host ignores `Accept-Language` on purpose (#2909), so `GET /api/me/events` alone reads it: the app names the language chosen in it.
- **The screen.** `MyEvents` (library) is the list with «Прочитати все», the detail sheet, the deferred «Сховати» and the empty, loading and failed states; the app gives it the person at `/me/notifications`, and `?item=` is the opened event, so the phone's «back» closes the sheet.
- **Where a key leads.** `ShellTarget`: a class (`/me/event/{id}`) opens in the app, any other page in the browser. The same rule holds for every address, a link from another app included (#13832): `Routes.razor` asks `ShellTarget.Draws` before each move, and a page the app does not draw opens in the browser. An action that is taken in a sheet of the web opens «Події» there.
- **«Back» over a sheet a link opened (#13839).** The web view offers «back» only a step the person made by a touch, so after a start from a link it offers none and the system closed the app. A page with an open sheet says so to `ShellBack`; `MainActivity` asks it after the web view, and the sheet closes to its list.
- **The bell.** `ShellNewEvents` reads the count at the sign-in, on every move between screens, after a change in the list and when the app comes back to the front.

## «Потребує дії» above the classes (net11 3.9f, #13856)

- **What moved.** `NeedsActionList` (the title with its count, or the one row «nothing waits») and `NeedsActionRow` (one row) are cut from `NeedsActionBlock`, unchanged in markup. The web's block keeps what is its own: which rows, the sheets a press opens and the two rows of the device.
- **The words are the server's.** `INeedsActionRows` (host) turns an action item, a closed class, an ending membership and the reminders into a `MyAction`; the web draws from the same object, so the two cannot say different things.
- **The client.** `IMyActionsClient`; the app's is `GET /api/me/actions`, which takes the person from the token and reads `Accept-Language`. The stored actions are the list and their failure is an error; whatever is read beside them is left out when it fails.
- **The role reminders.** They ask about a `ClaimsPrincipal`, and a token has none of the web's: `IPersonPrincipalReader` builds the one a sign-in would give. `PersonFactsReader` uses it too.
- **Where a row leads.** `ClassId` opens the class in the app, `Href` a page of the web; the block is drawn only for a host that takes both.

## «Як пройшло?» in the app (net11 3.9g, #13864)

- **What moved.** `TrustReflectionSheet` (host → library) and its contract `ITrustReflectionClient` with its records (→ `FlowOS.Web.Contracts/Student`, namespace unchanged). The web draws it as before.
- **What a host says.** `KeysInside`: it draws no dock, so the keys are the foot of the sheet on a phone too. `OnFailure`: a failure the host answers itself (the session has ended).
- **The client.** The app's is `/api/me/reflections/{occurrenceId}` (the question, `presence`, `signals`, `finish`, `credit`). The person is the token's; the question of another person is 404, and the aggregate takes an answer only from a participant. A choice already stored is told apart (`already_answered`): after an answer lost on the way the second attempt goes on.
- **The photo of an edge** is an address (`PhotoSrc`), the host's own path; the app's client makes it whole.
- **Where it opens.** `/me/feed?close={id}`, as on the web, and a link or an event with `/me/close/{id}` leads there (`ShellTarget`). `MyAction.ReflectOn` names the class; a host that does not take `OnReflect` opens the row's page of the web.

## The calendar in the app (net11 3.9h, #13874)

- **What moved.** `FlowCalendar` and `CalendarDayRow` (host → library), unchanged in markup. Words and dates are written in the language of the interface (`CurrentUICulture`): in the app the other culture is the device's. «Now» is read from `StudioTime`.
- **The rows.** The web's rows are the items of many feed sources, and most of them cannot cross the network. `CalendarClass` (`FlowOS.Web.Contracts/Feed`) is what the calendar reads of any of them, as plain data; `CalendarClassTests` fails when a member of `IEventFeedItem` is neither carried nor named as left out.
- **The client.** `IMyCalendarClient`; the app's is `GET /api/me/calendar` (own classes, and whether the person creates classes) and `/api/me/calendar/followed`, a window of at most 43 days. The host answers with the loaders of `/calendar`, for the roles and the space a sign-in gives the person of the token (`IPersonPrincipalReader`).
- **The dock.** The app draws the library's `FlowDock` («Меню» came with #13900, below). An open sheet carries its own keys, and the dock is not drawn while one is open (`ShellBack.HasOpen`).
- **The page's layout** is the library's (`app.css`, `.flow-content:has(.cal-shell)`), so the app's scroller carries that name on this page.
- **Where a class opens.** `/calendar?event={id}` for a booked class or one to book, `?close={id}` for the question about a finished one. A class the person leads or hosts, and «Створити заняття», open on the web.
- **The names of disciplines** come from `config/disciplines/taxonomy.json`, built into the app (`ShellDisciplines`).

## Messages in the app (net11 3.9i, #13892)

- **What the app draws.** The library's own page `/me/messages` (`InboxMessagesTab`, `InboxConversation`), not a copy: the app's router finds it, and `ShellTarget.Draws` says which addresses it may show. Of the conversations that do not exist yet the app starts the person's own: with «Підтримка FlowOS», and with a person or a space (below, #13941).
- **What moved.** `DraftStore` (host → library, `Drafts/`). `MediaAddress` makes an address of a photo whole for a page that is not served by the site; `ScreenFailure` is a cascaded question a screen asks its host before it shows a failure of its own.
- **The clients.** `HttpConversationsClient`, `HttpTeamChatClient` and `HttpUserTemplatesClient` over `/api/me/conversations`, `/api/me/team-chats` and `/api/me/message-templates`. The person is the one of the token; someone else's conversation answers 404, as one that does not exist.
- **What opens on the web.** A team chat, and a conversation the person leads for a space. The list shows them; the server answers `409 opens_on_web`, the app steps back to the list and opens the page over it.
- **New messages.** There is no live connection: while the app is in front, `ShellLiveSignals` asks every 15 seconds. A re-read that fails keeps what is on the screen.
- **«Назад».** «‹» takes back the step that opened the conversation, or gives its place to the list when a link opened it. A sheet the page opened over itself (the templates) is no step of the history, so `SheetHostState.CloseInPlace` tells the shell how to close it.
- **The keyboard.** The page is resized above it (`WindowSoftInputModeAdjust="Resize"` and `SafeAreaEdges="All"`): the web view does not resize itself.
- **Words of a day** are written in `CurrentUICulture`: in the app the other culture is the device's.

## The person's settings in the app (net11 3.9i, #13890)

- **What the app draws.** Its own page `/settings` (`SettingsPage`) over new parts of the library, `Components/Shared/Settings`: `MySettingsHead`, `MyProfileFields`, `MyNotices`, `QuietHoursSheet`. The web's bodies (`PersonalInfoSettingsBody`, `NotificationsSettingsBody`) stay in the host: they carry Google Places and the browser's push. The sheet «Аватар» is one for both (`PersonAvatarSheet`, #14123): each host says how a photo is kept. Its crop editor is `js/photo-crop.js`, which the app packs with `crop-geometry.js`.
- **The client.** `IMySettingsClient`: `MySettingsClient` in the host (the same clients and rules the web's bodies use) and `HttpMySettingsClient` over `/api/me/settings/…`. The person is the one of the token; no request names one. A space named for a Telegram link is held to those the person learns at.
- **A read makes no link.** A Telegram link is made when «Підключити» is pressed, never by opening the page: a new one ends the one the person may be on the way with.
- **The push of this phone** is asked of the system (`IShellNotificationPermission`, the rule in `ShellNotificationRule`): allowed, not asked yet, refused. A build without push has no such row.
- **«Назад»** leaves a category for the list and the list for the screen before it. A sheet over the page tells the shell (`OnSheet`), and the dock steps aside for it (`ShellBack.CoversDock`).

## The menu in the app (net11 3.9j, #13900)

- **What the app draws.** The library's `LauncherSheet`, raised by the dock's «Меню», with its search (`MenuSearch`): the same component as the web, not a copy.
- **What moved.** The sheet read its places from eleven services itself. That reading is now `MenuReader` and `MenuSearchReader` behind `IMenuReader` and `IMenuSearch` (`FlowOS.Web.Contracts/Feed`): plain rows with their words, addresses and counts (`PersonMenu`). The sheet only draws. The web runs the same readers inside the circuit.
- **The client.** `HttpMenuClient` over `GET /api/me/menu`, `GET /api/me/menu/cells` and `POST /api/me/menu/search` (the words of a search stay out of the address). The person is the one of the token. The words are the server's, in the language the app asks for; so are the release flags: a row behind a flag is in the answer or is not.
- **The person's part.** The app signs out by its own means, so it hands its `PersonCard` to the sheet (`FlowDock.MenuPerson` → `LauncherSheet.PersonPart`). It is drawn from 1024 px; on a phone the person is behind the photo in the header, as before.
- **Where a row opens.** On the screen of the app when there is one (`ShellTarget.Draws`), else on the web over the app. The app's feed is «Актуальне» only, without a search, so `/me/feed?group=…` of any other cell is the web's.
- **A result of the search (#14125).** The app has no filtered cell, so the first-party answer carries up to 50 rows of a cell with the page of each (`MenuSearchRow.Href`, `FoundRowHref`): a class, «Як пройшло?», a followed teacher, a learning plan. A row opens its page and «усі ›» shows the rest in place. A row without a page (what a teacher leads, everything of a space) leads to its cell on the web. The web's own menu gets no pages and opens the cells as before.
- **«Назад».** `FlowDock.OnColumn` speaks of the menu too, and `StepBack` closes an opened tile, then the menu.
- **What is kept.** `LauncherMenuCache` holds the last menu, so the next opening has it at once; the layout drops it when the person changes.

## The person's payments in the app (net11 3.9k, #13903)

- **What moved.** `MyPaymentsBody` (host → library, `Components/Shared/`). The web's page `/me/payments` and the app's own page draw the same body. The address of a receipt comes with the row (`StudentPaymentRowDto.ReceiptHref`): the server knows the provider and the release flag, the body does not.
- **What the host answers.** `OnOpen` / `OnClose` (the app's «back» closes the sheet), `OnSheet` (the question before an order is cancelled is a sheet that is not in the address), `OnWeb` (the card payment and the receipt open on the web), `OnFailure` (a session that ended). Without them the body behaves as it did on the web.
- **The clients.** `HttpStudentPaymentHistoryClient` over `GET /api/me/payments` and `HttpStudentShopOrderClient` over `/api/me/orders`. The person is the one of the token; someone else's order answers `409 not_cancellable`, as one that is not waiting. No route opens a checkout.
- **After the web.** The page reads again when the person comes back from the browser and keeps what is on the screen while it does, or when the read fails.

## The person's memberships in the app (net11 3.9l, #13905)

- **What the app draws.** The library's `MyMembershipsPage` on `/me/memberships`: the same component as the web, with the list, the panel of one membership and the steps of a shared one.
- **The layout.** `Pages/Student/_Imports.razor` of the library names no layout any more. Each router gives its own (`MainLayout` on the web, `ShellLayout` in the app), so a student page is drawn by either without a wrapper.
- **The client.** `HttpStudentMembershipsClient` over `GET /api/me/memberships`, `GET /api/me/memberships/{id}`, `POST …/invites`, `POST …/children`, `DELETE …/members/{memberId}` and `POST …/leave`. The person is the one of the token; the detail of a membership that is not theirs is empty, a change to it is 404. A refusal of the domain is 409 with its code.
- **The release flag.** Inviting is behind `Release.Memberships.Shared`, and the app has no configuration of its own. The server answers it with the detail (`SharedMembershipView.TakesInvites`), and refuses an invite or a child while it is off.
- **The invite link.** It is an address of the site, so the page asks `IPublicOrigin`; the app answers with the server's address (`ShellPublicOrigin`), not with its own `https://0.0.0.1`.
- **«Назад».** A panel opened from the list is closed by a step back in the history, so «back» on the list leaves the page. A panel opened by a link gives its place to the list, as before. This is so on the web too.
- **The return from the web.** Renewal, payments and the profile of a teacher open over the app. On the return the layout tells the page (`ScreenReturn`), and it reads again without losing what the person was in the middle of.
- **A link to a new tab.** On Android the web view hands it straight to the browser with the view's own address, which leads nowhere. `own-links.js` takes the `target` off a link of the app's own origin, so the router decides where it opens.
- **From «Актуальне».** A row that leads to a page the app has (a membership that is ending) opens it in the app; the rest opens on the web.
- **What failed.** The page asks the shell first (`ScreenFailure`): no network and a stopped session are the shell's screens. A shared membership whose people were not read says so and has «retry»; before, it said «loading» for good.

## The person's learning plans in the app (net11 3.9m, #13921)

- **What both draw.** The list is `MyPlansBody` of the library and the sheet is `EnrollmentDetail`. The web's page `/me/plans` moved to the web project and holds the body; the app has a page of its own at the same address.
- **Where a plan opens.** The web opens it in the feed's cell «Навчання» (`/me/feed?group=enrollments&item=…`), and the app has no such cell. The app opens the same sheet over the list, `/me/plans?plan=…`, so «back» closes it. A link to the web's place, from a tile of «Меню» or from outside, leads there: `ShellTarget.InApp` reads the query too.
- **The client.** `HttpEnrollmentClient` over `GET /api/me/plans`, `GET /api/me/plans/{id}`, `POST …/steps/{stepId}/complete`, `POST …/withdraw` and `GET /api/me/plan-paths/{pathId}/steps`. The handlers check the owner of a plan, not its student, so the server first finds the plan in the list of the token's person and takes the owner from there; any other plan is 404. A refusal of the domain is 409 with its code, and the sheet says it in words.
- **What the sheet needs of a plan.** Its steps only, so `EnrollmentDetail` asks `IPlanStepsReader` and not the author's `ILearningPathClient`, which the app does not have.
- **What failed.** The list and the sheet ask the shell first (`ScreenFailure`). A sheet that was not read says so and has «retry», on the web too; before, it stood with no steps.

## The person's teachers in the app (net11 3.9n, #13923)

- **What moved.** `MyTeachersView` (host → library, `Components/Pages/Student/`) with `DockPageActionTargets`. The web's page `/me/teachers` reads its release flag and draws the view; the app's own `TeachersPage` draws it at the same address.
- **One reader.** The view asked nine clients, which on a phone would be a wait each. It now asks `IMyTeachersPageReader`: the page («Мої» and «Обрані»), «Поруч», the classes of one teacher or space, the favourite mark. The host's reader is made of the same clients as before, so what is shown on the web did not change. A photo or the next class of a space that cannot be read is left out; the list still stands.
- **The person.** The reader is asked about a person, never about the circuit: `IViewerProfileCityClient.GetCityAsync(person)` reads the city of the one who asks.
- **The client.** `HttpMyTeachersClient` over `/api/me/teachers` is both the reader and `IMyTeachersClient` (the card, the sharing sheet, the removal). It makes the address of each picture whole, because the app is not the server that keeps it. A refusal of the domain comes back as the exception the sheet reads.
- **The release flag.** `Release.Relationships.TeachersPage` comes with the page (`SettingsOnly`): while it is off, the app shows the older list, as the web does.
- **«Назад».** The view keeps the addresses it opened. Closing a card or a sheet steps back to the one it was opened from; one opened by a link gives its place to the list. This is so on the web too.
- **What failed.** The page and the sharing sheet ask the shell first (`ScreenFailure`). A write that did not reach the server keeps the sheet open and says so; before, it ended the circuit.

## The person's requests for a class in the app (net11 3.9o, #13932)

- **What both draw.** `MySeekRequestsBody` and the form `SeekRequestSheet` moved to the library. The app has a page of its own at `/me/requests`; it only says how a sheet is opened and closed, so «back» closes a request (`?request=`) and the form (`?new=1`).
- **The client.** `HttpMySeekRequestsClient` over `GET` and `POST /api/me/requests` and `POST …/{id}/renew`, `…/{id}/withdraw`. The handlers refuse a request that is not the caller's, and that answers 404. A refusal of the domain is 409 with its code, and the form says it in words.
- **The form's one write.** `SeekRequestSheet` sends a `SeekRequestDraft` through `ISeekRequestSender`. The public form `/шукаю` keeps `ISeekFormClient` on the web, which also knows the links of a space and of a teacher; on the web one class is both, so there is one rule of what is complete. The app has the public form since #14038 (below).
- **The release flag.** It is the server's: while «Шукаю» is off the API answers `seek_off` and the shell leaves for the feed, as the web's page does.
- **Two lists inside the app.** The cities (`ShellCities`, the repository's `cities.json`) are new. The disciplines now carry which ones are private: the rule moved to `DisciplinePrivacy`, one for the host and the app, so the form offers the same list on both.

## Feedback about FlowOS in the app (net11 3.9r, #13942)

- **What both draw.** `MeFeedbackBody` holds the form and the sent screen; the state is the address's query on both. The web's page reads who the sender is and still posts the native form to `/public/feedback`, so it works without a circuit. The app gives the body `Send` instead.
- **The client.** `HttpFeedbackClient` over `POST /api/me/feedback`: a `FeedbackDraft` goes, a `FeedbackReceipt` (the number and the error number) comes back. The person is the token's.
- **One intake.** `FeedbackIntake` stores the report and writes its text into the conversation «Підтримка FlowOS»; the web's endpoint and the app's both call it. The first word of that message («Помилка», «Ідея») is the server's, so the client names the language of the interface.

## The person's disciplines in the app (net11 3.9p, #13938)

- **What both draw.** `MyDisciplinesView` of the library: the head and `StudentDisciplinesBoard`. The web's page `/me/settings/disciplines` and the app's own `DisciplinesPage` at the same address hold it. The web's page is in the host, not in the library: the app's router reads the library too, and one address in both stops the app at start (`AppRoutesAreUniqueGuardTests`).
- **One client.** The board asked for the profile, the catalogue and the account's name. It now asks `IMyDisciplinesClient`: one read (what is chosen, the directions, the disciplines) and one write. The catalogue comes with the page, so the app carries no second copy of it.
- **The API.** `HttpMyDisciplinesClient` over `GET` and `PUT /api/me/disciplines`. The profile keeps the words it is given, so the endpoint takes only those of the catalogue or ones the person already has; anything else is 400. A refusal of the domain is 409 with its code.
- **A write at a time.** A write carries the whole choice, and on a phone it takes a while. A tap made meanwhile waits for it and goes with the next write, so the last choice is the last written. A write that failed puts the marks back to what is saved and says so where the person tapped: in the open sheet, or over the list.
- **«Назад».** Opening a direction is one step of the history, and closing it takes that step back; one opened by a link gives its place to the list. This is so on the web too.

## A new conversation in the app (net11 3.9q, #13941)

- **What the app draws.** `/me/messages/c/new?with={person}` and `?space={space}` of the library's own `/me/messages` page: «Написати» of «Мої викладачі», «Мої оплати» and «Мої абонементи». The first message starts the conversation and the address becomes its own; a pair that already has one opens it.
- **The API.** `GET …/conversation` and `POST …/messages` under `/api/me/people/{id}` and `/api/me/spaces/{id}`. The person writes as themselves. Someone they have no basis to write to answers as one that does not exist.
- **What stays on the web.** Any other parameter of that address: `as` (writing for a space), `card` (a teacher's profile attached), `team`, and the picker, which lists the people of a space.

## The person's «Безпека» in the app (net11 3.9s, #13952)

- **What the app draws.** The category `?active=security` of its `/settings`, over `MySecurityBody` of the library: the ways to sign in with their state, and the switches «Бачать викладачі» and «Бачать простори». The switches (`ContactShareRows`) are drawn by the web's `SecuritySettingsBody` too; the web's body stays in the host, because its keys are native forms that rewrite the cookie.
- **What stays on the web.** Every change of a way to sign in. Its key opens the same section in the browser, and the app reads again on return. `/api/me/security` has no route for such a change: the token of the app lives for weeks. Some changes (the phone, the e-mail) renew the account's security stamp, and then the app asks to sign in again.
- **«Інші пристрої» is not drawn in the app.** On the web it signs out everything but that browser, so pressed from the app it would sign out the app, against its own words «крім цього пристрою».
- **The client.** `IMySecurityClient`: `MySecurityClient` in the host and `HttpMySecurityClient` over `GET /api/me/security` and `PUT /api/me/security/sharing`. The phone comes masked by the server.
- **«Назад»** returns to the page the section was opened from (the list, the card of a teacher), or to the list when the app began with it.

## The person's «Приватність» in the app (net11 3.9t, #13964)

- **What the app draws.** The category `?active=privacy` of its `/settings`, over `MyPrivacyBody` of the library: the cookie choice, the copy of the data, the correction and the deletion, each with the state of its request. The rows (`PrivacyRow`), the confirmation (`PrivacyConfirm`) and the sheet of the correction (`PrivacyCorrectionSheet`) are the web's own, moved to the library; the web's `PrivacySettingsBody` stays in the host and draws the same parts.
- **What stays on the web.** The cookie choice, the file with the data, and the deletion of the account: their rows open the same section in the browser, and the app reads again on return. `/api/me/privacy` has no route for the file or the deletion, because the token of the app lives for weeks.
- **The client.** `IMyPrivacyClient`: `MyPrivacyClient` in the host over `IPrivacyRequestClient`, and `HttpMyPrivacyClient` over `GET /api/me/privacy`, `POST /api/me/privacy/copy` and `POST /api/me/privacy/correction`. The correction carries `Accept-Language`, because its first words in the conversation are the server's.
- **«Назад»** returns to «Безпека» when it led here, to the page the section was opened from otherwise, or to the list when the app began with it.

## The catalogue «Знайти» in the app (net11 3.9v, #13973)

- **What both draw.** `CatalogueView` and `CatalogCard` (host → library, `Components/Pages/Public/`). The web's `PractitionerDirectoryPage` keeps what only a site has: the title, the tags for sharing and search, and the hand-off of the prerender (`Kept` and `OnRead` of the view). The app's `CataloguePage` stands at the same address, `/practitioners`; the filters are the query in both.
- **One reader.** The view asked seven services of the server; it asks `IDirectoryReader` now: what the filters offer, the teachers, the spaces, the totals, the schedule of the cards. The host's `DirectoryReader` is made of the same clients as before. The lists and the totals are read together, not one after another, and an answer for filters that are no longer chosen is dropped.
- **The client.** `HttpDirectoryReader` over `/api/me/catalogue`. The lists are asked with a body: every discipline chosen at once is longer than an address may be. A list is at most 480 rows. The catalogue is public, so the token's person changes one thing: their own city stands first.
- **The amenities and the directions** come with the filters, so the app carries no copy of the catalogue file.
- **«Записатися»** opens the class over the list in the app (`?event=`), as over the calendar; closed, the list stands with its filters, and after a booking the free places are counted anew. On a phone the open sheet folds the list into a band, so the page has nothing left to scroll and forgets the place; `list-place.js` of the app keeps it, for every page of the app that opens a sheet over its list (`SheetPage`). The key of a space that lets halls by the hour leads to the page of the space.
- **What stays on the web.** The page of a teacher, the page of a space and the tab «Заняття» (`/classes`). The closing line «become a teacher» is for a visitor without an account and is not drawn in the app. The city chosen before is kept on the phone, as the site keeps it in the browser (`visitor-city.js`); the raised pill of the switch is placed by `segmented.js`. Both were a part of the site's `app.js` and are files of their own now, for the app loads them too.
- **The photos.** `MediaImage` takes the server's address (`MediaHost`), so the app asks for the same small copies as the site, not for the originals.

## The class catalogue «Заняття» in the app (net11 3.9x, #13990)

- **What both draw.** `ClassesView` with `ClassCatalogueCalendar`, `ClassCatalogueWhen` and `ClassCataloguePreview` (host → library, `Components/Pages/Public/`). The web's `ClassCataloguePage` keeps the four addresses and the head: the title, the tags for sharing and search, the structured data. The app's `ClassesPage` stands at the same four addresses; the filters are the query in both.
- **The types.** What a page is made of (`ClassCatalogueTarget`, `ClassCataloguePageContent`, `ClassCatalogueResolution`, the preview) went to `FlowOS.Web.Contracts`; the filter and the icons to the library beside the texts and the dates.
- **One reader.** The page asked the resolver, the client, the guides and the release flags; it asks `IClassCatalogueReader` now, and one read brings a whole page. The host's `ClassCatalogueReader` is made of the same services as before.
- **The client.** `HttpClassCatalogueReader` over `GET /api/me/classes`, `/calendar` (sixty days, asked only when the calendar or a date needs it) and `/peek`. A page the site answers with 404 is a 404 there too. Of a confidential class a row carries whether there is a place, not how many.
- **The directions and the cities** are the app's own copies of the repository's lists (`ShellCatalogue`, `ShellCities`): a page added after the build opens from the next build.
- **A class** opens over the page (`?event=`), from a row, from the calendar and from a preview; the preview closes first. The page is not read again under the sheet, so its place, its filters and the rows it had opened stay; after a booking it is read once and the places are counted anew. `BookingSheetPage` is what the app's two catalogues share.
- **What stays on the web.** The page of a teacher, the page of a space and the guides of the districts.

## Localization (net11 Л0, #11850)

Snapshot of `main` at `43f619f4`, a text scan of `src/` and `pro/`. Built-in .NET 11 validation localization was not tried here.

### Registration and pipeline

- `AddFlowOsLocalization()` (`Localization/LocalizationExtensions.cs`), called from `HostWebExtensions.AddHostWebPart8`, is the only `AddLocalization` call (`ResourcesPath = "Resources"`).
- `UseFlowOsRequestLocalization()` runs twice in `Program.cs`: early for `/s`, `/p`, `/pages`, `/help` (before the middleware that can answer 404 itself), and for every request after `UseAuthentication()`.
- There is no forms `AddValidation()` and no `AddDataAnnotationsLocalization()`; the one `.AddValidation(` is OpenIddict's.
- Cultures come from `SupportedCultures`; the default is Ukrainian.

### Culture providers, in order of precedence

| № | Provider | Answers from |
|---|---|---|
| 1 | `EmbedRequestCultureProvider` | `lang` of the frame URL, `/embed` only |
| 2 | `PublicPathCultureProvider` | the URL of a public page that has both languages |
| 3 | `UserSettingRequestCultureProvider` | the signed-in user's claim |
| 4 | `CookieRequestCultureProvider` | the switcher's cookie (`CultureEndpoints`) |

`Accept-Language` and the query string are left out on purpose.

### Resources (`Resources/Localization`)

| Resource | Keys (en / uk) |
|---|---|
| `AdminResource` | 4265 / 4265 |
| `PublicResource` | 3853 / 3855 (the two extra are Ukrainian plural forms: `LearningPath.StepCount.Few`, `LearningPlans.Students.Few`) |
| `SharedResource` | 2200 / 2200 |
| `StudioConditionsResource` | 31 / 31 |
| `ValidationMessages` | 20 / 20 |

### Form models with validation attributes

All are classes declared inside a `.razor` file, so the .NET 11 validation source generator would see none of them. No `IValidatableObject`, no own `ValidationAttribute`, no `[ValidatableType]`.

| File (under `Components/`) | Model | Attributes / with `ErrorMessageResourceType` |
|---|---|---|
| `Pages/Admin/Content/CreateContentPage.razor` | `CreateContentModel` | 4 / 2 |
| `Pages/Admin/Content/EditContentPage.razor` | `EditContentModel` | 4 / 2 |
| `Pages/Admin/Memberships/CreateMembershipPlanPage.razor` | `CreateMembershipPlanModel` | 4 / 4 |
| `Pages/Admin/Shop/CreateProductPage.razor` | `CreateProductModel` | 6 / 4 |
| `Pages/Practitioner/ContentHub/CreatePlatformContentPage.razor` | `CreateModel` | 4 / 0 |
| `Pages/Practitioner/ContentHub/EditPlatformContentPage.razor` | `EditModel` | 4 / 0 |
| `Pages/Practitioner/CreateStudioInstructorPage.razor` | `CreateInstructorModel` | 2 / 2 |
| `Pages/Practitioner/ProposeHostLeasePage.razor` | `ProposeLeaseModel` | 1 / 0 (shows the built-in English text, #13229) |
| `Pages/Practitioner/TeacherPlanFormPage.razor` | `PlanModel` | 4 / 4 |
| `Shared/FlowClientPicker.razor` | `InlineCreateModel` | 7 / 3 |
| `Shared/LearningPathEditor.razor` | `LearningPathEditorModel`, `StepEditorItem` | 4 / 2 |

So 8 files use `ErrorMessageResourceType` (the plan says 11). `DataAnnotationsValidator` is in 11 `.razor` files and `<EditForm>` in 12 (`GiftFields.razor` has a form without the validator). The two `ContentHub` pages render no validation message. `ValidationMessageStore` (server errors on fields) is used by `ServerFieldErrors.cs` and `GiftForm.cs`.

## «Запит», «Знайти» and «Заняття» on the app's own screens (net11, #13957)

- **Who gets which key is the server's answer.** `PersonFacts.CreatesClasses` and `LeavesRequests` (`GET /api/me/person`): the first is the role rule of the calendar's `Creates`, the second is «creates none, and `Release.Relationships.Seek` is on». The app reads no release flag of the server and draws no key until the person is known.
- **«Актуальне».** `UpcomingBookings` registers the page actions with the dock: «Знайти» first and «Залишити запит» in the title line, or, with nothing ahead, as the key of the empty state (boards `DockPrimaryActual`, `DockPrimaryActualEmpty`); who creates classes has «Заняття» first and «Знайти» in the title line. The web's «Запросити», «Попит» and «Шукаю зал» are not in the app.
- **The form.** On the web it is a sheet over the calendar or the feed; in the app it is `/me/requests?new=1`. Dismissed, it returns to the screen it was opened from; sent, it shows «Мої запити», as on the web.

## The person's «Що нового» in the app (net11 3.9u, #13970)

`/me/whats-new` left the library for the host again (layer 6 had moved it): the app has its own page at that address, and two pages of one address stop the app at start (`AppRoutesAreUniqueGuardTests`). What both draw is `WhatsNewList` in the library: it takes `MyWhatsNew` (the releases, the weeks that could not be read, the person's audiences, the day of the last visit) and keeps the tab in `?for=`. The host's page fills it from the embedded changelog, as before; `MyWhatsNewBody` fills it from `IMyWhatsNewClient`, which over HTTP is `GET /api/me/whats-new`, and tells the visit by `POST /api/me/whats-new/viewed`. The read marks nothing, so a repeated one clears no dot. The audiences are `ChangelogAudiences.Of` on both sides, from the roles a sign-in would give.

## The page of a teacher in the app (net11 3.9w, #13988)

- **One view, two hosts.** `TeacherView` in the library draws `/p/{slug}` from one record, `TeacherPage`, and everything it is made of moved with it (`PublicHero`, `PublicDeskFrame`, `Gallery`, `PeerTeachers`, `PractitionerDeskSchedule`). The page of the site stays in the host: it has the head, the prerender, the booking sheet, the learning plans and the sign-in. Its parts reach the view as content and events.
- **The read.** `ITeacherPageReader`: `TeacherPageReader` in the host composes the page and publishes it on the site; over HTTP it is `GET /api/me/catalogue/teachers/{slug}`. It answers what anybody sees at the address; a profile that is not public is a 404 for its owner too. Only `Favorite` depends on who asks, and it is null for the teacher themselves.
- **The app.** `TeacherPageBody` reads and shows the page; `TeacherPage.razor` opens a class over it (`?event=`), as the catalogue does. The page is the whole screen: `ShellTarget.IsTeacher` takes the app's head and dock away, and «‹» of the photo goes back, or to «Знайти» when the page was opened by a link. `?book=` of the site becomes `?event=`, and `?sheet=gifts` is the app's too (#14051); `?plan=`, `?start=`, `?follow=` and the pages under `/p/{slug}/` open in the browser.

## The page of a space in the app (net11 3.9y, #13999)

- **One view, two hosts.** `SpaceView` in the library draws `/s/{slug}` from `StudioPublicHome`, with the desktop frame, the phone's front door and its seven sheets; `SpaceOffView` is the switched-off space. The page of the site stays in the host: the head, the prerender and its hand-off, the follow of a guest, and the sheet of the learning plans, which is the web's own; the request to a teacher is in both (#14074).
- **The read.** `ISpacePageReader` is for the app alone: the site keeps what it read from the prerender for the circuit. Over HTTP it is `GET /api/me/catalogue/spaces/{slug}` and `PUT …/favorite`. The answer is what anybody sees at the address: the accounts behind the names of the teachers are left out, and whether one of them can be offered a class is a flag.
- **The app.** `SpacePageBody` reads and shows the page; `SpacePage.razor` opens a class over it (`?event=`). `/s/{slug}/book/{class}` becomes `?event=` of the page. «Купити» is the app's own screen (#14003); «Знайти вільний час» of the sheets, the pages the space writes, `?sheet=propose`, `?sheet=learning`, `?plan=` and `?handoff=` open in the browser.
- **The sheets.** They are places of the address on both sides. On the site `studio-sheets.js` keeps the history itself; in the app the script is loaded with `data-routed` and changes the address through the router, because an entry pushed past the router makes its «back» count wrong. While a class is open over the page, the sheet under it takes no gesture (`data-sheets-under`).

## Buying a plan of a space in the app (net11 3.9z, #14003)

- **The same parts, two screens.** The page of the site keeps the sign-in and the checkout. What a person buys for themselves is drawn from the library on both: `PurchaseShell` (the top row «‹ Назад» and the styles of everything inside), `PlanOfferView` with `PlanOfferHead`, `PlanSpaceTerms`, `PurchaseWays` and `PurchaseConsent`, and `PlanPurchaseCard`. The words are in `PlanPurchaseText`.
- **The app's half.** `PlanPurchase` reads `IPlanOfferClient`; over HTTP it is `GET /api/me/studios/{slug}/plans/{planId}` and `POST …/purchase`. The host's `PlanOfferClient` asks the same `IMembershipPurchaseClient` as the page, so the refusals and the terms are the site's. Reading makes no card of a client in the space.
- **«На місці» ends in the app.** An unfinished purchase is answered as it stands, so a repeated press buys once. A purchase waiting for the desk is shown as such whenever the screen is opened.
- **A card is taken on the provider's own page**, opened over the app (#14114). `POST …/card` makes the purchase, opens its payment and answers the address (`PlanCheckoutDto`, which never writes it out), so the key is pressed once; whoever comes back with the payment unfinished finds the key again, for the same payment; the refusal of the provider is told beside the key. A purchase begun in the app sends no «purchase requested» conversion; the site does. `CardBegun` is a pending payment under the order of the purchase: such a purchase is continued by the same call at the price agreed. On the return the app reads the server and says bought, being settled or cancelled. The same is asked when the app comes to the front with a purchase that waits. A begun payment is handed back by `CheckoutResumption` whichever provider holds it, so a second purchase is not offered beside it. When every payment of the purchase was refused by the bank or expired, the server tells no attempt and the plan is offered again with both ways to pay, as on the site (#14012).
- **A gift (#14033).** `?gift=1` and the tab «У подарунок» open `PlanGiftPurchase` in the app. The form (`PlanGiftOffer` over `GiftFields` and `GiftForm`) and what came of it (`PlanGiftState`) are the library's, drawn by the page of the site too. `POST …/gift` makes the purchase with its words and opens the payment; an unfinished gift is answered as it stands, so a repeated press buys once. The card is taken on the site's page at `?gift=1`, which continues that payment. `GET …/gift/{purchase}` says paying, not paid or ready to its buyer only; the code is in that answer and nowhere else (`PlanGiftDto.ToString` leaves it out). A gift begun in the app sends no «purchase requested» conversion; the site does.
- **What stays on the web.** The address a payment returns to (`?purchase=`, which may be a gift): `ShellTarget` sends it to the browser.
- **The screen** is a step of its own: no head and no dock of the app (`ShellTarget.IsPurchase`, `sh--step`). «‹ Назад» is the step back; opened by a link, it leads to «Мої абонементи».

## The gift of a teacher's plan in the app (net11 3.9af, #14051)

- **One view, two hosts.** `TeacherGiftView` draws every state of `/p/{slug}/buy/{plan}`: the form, waiting, closed, ready. The page of the site keeps the sign-in with the words kept over it, the ad conversion and the privacy link; the app's half is `TeacherGiftPurchase`. The list of plans sold as a gift, `PublicTeacherGiftPlans`, is a part of `TeacherView` and comes with the page (`TeacherPage.Gifts`).
- **The client.** Both read `ITeacherGiftOfferClient`; over HTTP it is `GET /api/me/catalogue/teachers/{slug}/plans/{plan}/gift`, and `GET` and `PUT …/gift/{order}`. An order is told to its buyer only. While the gift of a teacher is switched off nothing is offered; an order placed before stays readable.
- **One order.** The screen names the order before it sends it, so the same one sent again after a lost answer is the order already placed. Until the server answers, the words cannot be changed.
- **No payment.** The money goes to the teacher directly. The screen reads the order anew when the app comes to the front; the code is in that answer and nowhere else (`TeacherGiftOrderDto.ToString` leaves it out).
- **The screen** is a step of its own (`ShellTarget.IsGiftOfTeacher`, `sh--step`). After ordering, `?order=` takes the place of the form, so «‹ Назад» leads to where the form was opened from. Signed out, the address is the site's.

## The shop of a space in the app (net11 3.9aa, #14019)

- **One view, two hosts.** `ShopShelf` draws the shelf of `/s/{slug}/shop` from one record, `SpaceShop`, and `ShopOrderSheet` the order. The page of the site moved to the host: it has the head, the prerender and the guest. A guest's order, which needs a code, is the site's alone: the app has no guests.
- **The read.** `ISpaceShopReader` is for the app: `GET /api/me/studios/{slug}/shop`. It is composed from the same clients as the page; what the space keeps for itself about a product (from what number to order more) is left out. `PublicSpaceGate` holds the rule of `PublicSurfaceExistenceMiddleware` for a request with no public address: the space works, and a withheld one exists for its own review account only. `SpacePageReader` asks it too.
- **The order.** `PUT …/shop/orders/{orderId}` with the product, the number and the price shown, for the person of the token. The sheet names the order before it sends it, so the same order sent again after a lost answer is the one already placed and takes no more stock. A product that sold out, has fewer left or costs something else now is a 409 with the product as it is, and the sheet says so in the words of the site.
- **The app.** `SpaceShopBody` reads and shows the shelf, `ShopPage.razor` holds the open product in the address (`?product=`), so «back» closes it first. The screen has the top row of its own (`ShellTarget.IsShop`, `sh--step`): «‹» with the name of the space leads to its page, as on the site; «‹ Назад», drawn when there is no space to name, is the step back.

## Activating a gift in the app (net11 3.9ab, #14024)

- **One view, two hosts.** `GiftRedeemView` draws every state of `/gift/{code}` from a `GiftSheet`. The page of the site keeps the sign-in, the limit of lookups across the prerender and the head of the document; the app's half is `GiftActivation`.
- **The read and the press.** `IGiftRedemptionClient` (its contract is in `FlowOS.Web.Contracts` now); over HTTP it is `GET /api/me/gift/{code}` and `POST …/activation`. The person is the token's, never a parameter.
- **The code is a credential.** The segment before it is called `gift` so that `SecretPathRedactionEnricher` and the trace processor mask it with no rule of their own; the client names neither the code nor the address in an error. Looks and presses spend the same count by address as the page of the site (60 in 15 minutes); past it the API answers 429 `gift_lookups_spent` before it looks the code up, and the screen shows «Забагато спроб». The general limit of requests stays `rate_limited` and reads as a failure to try again.
- **Signed out, a gift is the site's** (`ShellTarget.DrawsFor`): the app's sign-in does not come back to a link, and a gift is mostly opened by somebody new.
- **What stays on the web.** Buying a gift (`/s/{slug}/buy/{plan}?gift=1`), the terms and the refund rules.

## A web view too old for the app (#13981)

- **The limit is Chrome 111** (`ShellWebView.Lowest`). `blazor.webview.js` does not parse below 80; the library's colours are made with `color-mix`, known from 111, so between 80 and 110 the app would start and be drawn wrong. Raise the number when the library starts to need something newer.
- **Where it is asked.** `App.CreateWindow` reads the version from the default user agent before the page of the app is made. A version that cannot be read does not stop the app.
- **What is shown.** `OldBrowserPage` instead of `MainPage` (boards `AppOldBrowser`, `AppOldBrowserDark`): the library's `AppOldBrowser` written out once as plain HTML by `HtmlRenderer`, with a stylesheet of its own, `wwwroot/old-browser.css`, that uses nothing an old web view would drop. There is no script and no Blazor on it.
- **The key** opens the store's page of the package that Android names as the web view of this phone.
- **The lowest Android is 8** (API 26, owner 2026-12-31). On a Galaxy J5 with Android 7.0 the store updated Chrome from 75 to 101 and offered nothing newer, so the page led nowhere there.

## The form «Шукаю» in the app (net11 3.9ab, #14038)

- **What both draw.** `SeekForm` of the library: the head, the chips, the two catalogues, what is missing, a refusal in words and «Запит надіслано». It gets `SeekFormView` (no id of the space or of the teacher) and the choice of the address, and hands a finished `SeekRequestDraft` to its page.
- **What stays the web's.** `SeekFormPage`: the release flag, the page title, a guest's ways to sign in and the sending after them. `ISeekFormClient` and `SeekFormTarget` (with the ids) stay behind it.
- **The client.** `ISeekFormReader`: on the server `SeekFormReader` over `ISeekFormClient`, in the app `HttpSeekFormReader`: `GET` and `POST /api/me/catalogue/{spaces|teachers}/{slug}/request`, `GET …/request/{id}` and, for the general form, `POST /api/me/requests` and `GET /api/me/requests/{id}`. The general form needs no reading: its disciplines and cities are in the app. An unknown link is 404 `not_found`, the switched-off form 404 `seek_off`.
- **One request.** A repeat after a lost answer is joined to the live request by the domain's rule, so the app needs no key of its own.
- **Where it opens.** At the site's three addresses, under the head of the public site. After sending, the address of «Запит надіслано» takes the place of the form's, so «back» leads to where the form was opened from. A signed-out person's link stays the site's: the app's sign-in does not come back to a link.

## The help in the app (net11 3.9ad, #14041)

- **One view, two hosts.** `HelpIndexPage` and `HelpArticlePage` left the library for the host (two pages of one address stop the app at start) and keep the address, the layout and the head of the document. The library draws `/help` in `HelpIndexView` and `/help/{slug}` in `HelpArticleBody`; where the articles came from is not their business: they ask `IHelpCatalogue` and `IHelpShotCatalogue`.
- **The read.** `GET /api/me/help` answers every published article with its pictures, the same for every caller: an article of a flag that is off is not in it, and what only the capture run needs (selectors, actions, states) is not sent. `ReadHelpCatalogue` reads it when the person signs in, and again when the help or «Чим допомогти?» is opened six hours or more after that (#14058): the articles already there stay until the new ones come, and when they do not come. It answers as the site's `EmbeddedHelpCatalogue` does: both search, group and match a page through `HelpArticleIndex`. A failed read is asked again at the next step of the person, or by the key on the page.
- **The pictures** are the site's files; `IHelpShotCatalogue.Root` says what stands before their name.
- **The answer to «Чи допомогла стаття?»** is `POST /api/me/help/{slug}/vote`, which moves the counter of the site. Only a published article is counted, and the caller is not kept.
- **The app.** `HelpReader` is the loading, the failure and the two views; `HelpPage` is both addresses in one component, so «‹ Довідка» of an article returns to the list it was opened from. The help has no head or dock of the app (`ShellTarget.IsHelp`, `sh--step`). The mark of the help stands first in the head of every page (`ShellReleaseFlagGate` names `Release.Help.Choice`) and opens «Чим допомогти?» in `HelpSheet` over the page, with the article of the page in it; the phone's «back» closes it as any sheet drawn in place. For a signed-out person the links open the site, where the help is public.
- **The person's classes in «Чим допомогти?»** are `GET /api/me/help/choice` (`HttpHelpChoiceClient`), the answer of the site's own `HelpChoiceClient`. `HelpChoiceState` keeps them for the one person they were read for: the app lives on after a sign-out. A failed read leaves the calm mark and the help itself.
- **What stays on the web.** «Гіди».

## The full schedule of a space in the app (net11 3.9ae, #14047)

- **One view, two hosts.** `SpaceClassesView` in the library draws `/s/{slug}/classes` and keeps the view, the period, the chosen day and the filter; it asks its host for a window of classes (`Read`) and for what stands under the schedule (`Under`). The page of the site stays in the host: the head of the document with its markup, which follows the classes on the screen (`OnRead`), and the embedded map, whose key works on the site alone. `PublicClassRow` and `FirstClassMark` moved with it.
- **The read.** `ISpaceClassesReader` is for the app alone. Over HTTP it is `GET /api/me/catalogue/spaces/{slug}/classes?from=&to=&head=`, at most 100 days; `head` brings what the page says about the space and is asked once. Descriptions, the photos of the teachers and the mark «not to be named in markup» are not drawn, so they are not sent. A space that is off or withheld answers `not_found`, like one that does not exist.
- **The app.** `SpaceClassesBody` reads and shows; `SpaceClassesPage.razor` opens a class over the schedule (`?event=`) and counts the places anew after a booking, in the period, the day and the filter the person left. `?view=` and `?month=` of a link are read as on the site. A failed read says so and offers to repeat it, also while paging: the head and the keys of the period stay.
- **The screen** is the whole phone (`ShellTarget.IsSpaceClasses`, `sh--public sh--inset`): «‹» and «Поділитися» of the frame, under the status bar. With no map the row under the schedule has the link to Google Maps.

## Joining a shared membership in the app (net11 3.9am, #14072)

- **One view, two hosts.** `MembershipJoinView` draws every state of `/m/{code}` from a `MembershipInviteSheet`. The page of the site keeps the sign-in, the limit of lookups across the prerender and the release flag; the app's half is `MembershipJoining`.
- **The read and the press.** `IMembershipInviteClient` (its contract is in `FlowOS.Web.Contracts` now); over HTTP it is `GET /api/me/m/{code}` and `POST …/joining`. The person is the token's, never a parameter.
- **The code is a credential**, and the segment before it is called `m`, as on the site, so the masks of the logs and of the traces cover it with no rule of their own. Looks and presses spend the count of the gift links (429 `gift_lookups_spent`).
- **The flag.** With `Release.Memberships.Shared` off the API answers 404 before it looks the code up, and the screen shows «Запрошення не знайдено», as the site does.

## The pages teachers and spaces write, in the app (net11 3.9ag, #14059)

- **One view, two hosts.** `PlatformContentPublicPage` and `PublicContentPage` left the library for the host (two pages of one address stop the app at start) and keep the address, the head of the document and their own reading. The article is `ContentPageView` of the library for both; the app gives it the site for the pictures (`MediaHost`) and the way back (`OnBack`).
- **The client.** `IContentPageReader` with `ContentPageAddress` (whose page, and which): on the server `ContentPageReader` over the clients the two pages read, in the app `HttpContentPageReader`: `GET /api/me/catalogue/{teachers|spaces}/{slug}/pages/{page}`. `ContentPageBody` draws the article, a missing page and a failed read with a retry.
- **Who sees it.** What anybody reads on the site: a draft, a page of a hidden teacher and a page of a space that is switched off or withheld (`PublicSpaceGate`) are 404 `not_found`.
- **Where it leads.** «‹ Name» goes back to the page of the author when it is behind this one and takes its place when it is not; the phone's «back» goes to where the page was opened from. A link in the text follows the rule of every link of the app; «Поділитися» gives the address of the site. A signed-out person's link stays the site's.

## Accepting an invitation in the app (net11 3.9an, #14077)

- **One view, two hosts.** `InviteView` draws every state of `/invite/{token}` from an `InvitationLanding`, inside the frame of `AccountLayout`. The page of the site keeps the sign-in, the limit of lookups across the prerender, the language and the theme; the app's half is `InvitationAcceptance`.
- **One acceptance.** `InvitationClient` spends a link of any of the three kinds for a signed-in person; the key of the site (`InvitationEndpoints`) and the API both call it. Over HTTP it is `GET /api/me/invite/{token}` and `POST …/acceptance`. `ByThisPress` tells an invitation just accepted from one accepted before.
- **The token is a credential.** `SecretPathRedactionEnricher` masks the segment after `invite`, on the site's own address too. Looks and presses spend the count of the site's page (60 in 10 minutes, 429 `invitation_lookups_spent`).
- **A link that does not open** leads a signed-in person home, not to the sign-in.
- **Signed out, an invitation is the site's** (`ShellTarget.DrawsFor`), as a gift is.

### A refused booking in the app's class sheet (#14071)

`FlowRevealedMessage` moved into the library: `EventStudentView` draws its `Notice` with it, and a host that counts its answers in `NoticeSequence` (`OpenClass`) has each one brought into view over the dock. The site's sheet passes no count and is as it was.

## «Запропонувати заняття» of a space in the app (net11 3.9al, #14074)

- **One sheet, two hosts.** `StudioRequestSheet` is given the teachers, whether «Коли» is days and parts of the day (`Dateless`) and the site for the pictures (`MediaHost`); it sends through one contract, `ISpaceRequestSender`. The app opens it at the site's address, `/s/{slug}?sheet=propose` (`ShellTarget`).
- **The teacher is named by a key.** `SpacePage.ProposeTo` replaces `CanPropose`: a key that is the same at every read and differs between spaces, and a name. `SpaceRequestSender` finds the account among the teachers of that space only, so neither an account nor a key of another space reaches anybody, and the accounts stay out of the answer.
- **The press.** Over HTTP it is `POST /api/me/catalogue/spaces/{slug}/propose`; the sender is the token's person. 404 for a space that is off, withheld or unknown, 409 with the domain's code for a refusal. `Release.Relationships.Seek` decides on the server how «Коли» is sent, as it did on the site; the page tells the app with `seekOn`.

## The learning plans of a teacher and a space in the app (net11 3.9ah, #14065)

- **One pair of sheets, two hosts.** `LearningPlanSheets` in the library draws the list (`?sheet=learning`) and a plan (`?plan=`) for `/p` and `/s`. The site's `PublicLearningPlans` keeps what «Почати» is there: the sign-in on the way and the return that starts the plan by itself (`?start=1`, which stays the web's). The app's `LearningPlanStart` starts it for the signed-in person and opens it among «Мої плани».
- **The client.** `ILearningPlanOffersClient` is for the app alone. Over HTTP it is `GET /api/me/catalogue/{teachers|spaces}/{slug}/learning-plans` and `POST …/{plan}/start`. Only the published plans of that page are answered and started, a second start answers the same enrolment, and a page that is unknown, off or withheld is `not_found`.
- **The read** waits until a sheet is opened; one read serves the list and its plans. A plan the page no longer publishes is told in the sheet.

## The queue of a full class in the app (net11 3.9aj, #14073)

- **The same sheet, two more bodies.** `OpenClass` draws `EventQueueView` for a person who waits and `ShortSheet` (board TakeSeat) for one a seat is held for; what it draws is `OpenClassAction`, decided by the host in `OpenClassClient`.
- **Three routes.** `POST /api/me/classes/{slotId}/queue`, `DELETE /api/me/queue/{entryId}`, `DELETE /api/me/classes/{slotId}/offer/{entryId}`. There is none for taking the seat: `POST /api/me/bookings` books it and answers the offer, so the seat is not handed on.
- **Joining again** is answered as joined, and after any join the sheet reads the class anew: what is read decides what is said, also when the answer was lost.
- **Leaving waits for its toast** (D52-R11), and the command goes also when the sheet is closed by then.
- **`IDevicePush`** tells a shared view whether notices are on. Only the app registers it.
- **A held seat of a hybrid class** is the hall while it has a seat, otherwise online, as on the web (#14075).
- **The answer that was lost, and the sheet left open.** A booking whose answer did not come is looked for (`IBookedClassClient`) before it is called a failure: with the last seat taken by the person, the class reads as full. `IDeviceReturn` (the app's `ShellBrowser`; the web has none) has the sheet read again when the app is in front, so «Взяти місце» pressed in a notice does not open the old queue.

## The note, writing and moving of a booked class in the app (net11 3.9ao, #14101)

- **What the app draws.** The sheet `BookedClass` has the row «Нотатка» with its edit sheet, «Написати» beside the teacher and the key «Перенести». Moving is a step of the sheet, `MoveBookingStep` (boards EventMoveOwn, EventMoveOwnLate); after it the address holds the class the booking is of now.
- **The API.** `PUT …/booking/note`, `GET …/booking/move` and `POST …/booking/move` under `/api/me/classes/{slotId}`. The booking is found by the token's person and the class, so no booking id is taken from the caller. A booking can be moved only to a class the step offers: of the same space, listed publicly, with a free place.
- **What is said.** The outcome of a move is the answer, also when nothing moved. When no answer came the move may have been made, so the sheet reads the booking again and does not say that nothing changed.
- **The site.** `EventDetail` keeps its own step, which shows the title and the time only; the address of «Написати» is one rule for both, `BookedClassFacts.WriteHref`.

## «Зберегти як» of a booked class in the app (net11 3.9ap, #14103)

- **One sheet, two hosts.** `ClassSaveAsSheet` draws the options; `CalendarEntry` is what goes into a calendar, with the page of Google Calendar and the `.ics` made from it. On the site the calendar is a list of three.
- **The phone's own calendar.** In the app «Запис у календар» opens a new event, filled in, in the calendar of the phone (`IDeviceCalendar`, `ShellCalendar`). The app asks for no access to the calendar; the person saves the event there. A phone with no calendar gets the page of Google Calendar in the browser.

## The app with no network (net11 3.9, #14129)

- **Who says it.** `ShellConnection` listens to the phone (`IShellNetwork`) and nothing else: «Немає інтернету» is said only on the phone's own «no network» (D29-K8). A server that does not answer stays the error of the screen with its retry.
- **At the start.** One who is not known to be signed in sees `OfflineStart` (board `Offline`) at once. When the network is back, the session is asked for again and the app opens by itself.
- **On an open screen.** `ConnectionBand` (board `ConnOffline`) stands under the head after 1.5 seconds. `offline-guard.js` stops a press, a submit and Enter while it is there; the screen is scrolled, and the phone's «back» still works.
- **The return.** After 1 and after 5 seconds the layout tells `ConnectionReturn`, and every state on the screen that could not be read runs its own retry (`ConnectionRetry` stands beside the retry key; `FlowErrorState` has it inside). Only what failed is read again, and nothing is sent by itself.

## The saved schedule in the app (net11 3.8, #14130)

- **The rules are ADR-0031's, and so is the code.** `OfflineSnapshotStore`, `OfflineSnapshotEntry`, `OfflineSnapshotWriter` and `OfflineSnapshotSetting` moved to the library; the app loads the site's `offline-snapshot.js` (what is kept, for how long, for whom) and `offline.js` (the words). The copy lies in IndexedDB of the app's web view; the backup of Android is off for the app.
- **The flag.** `/api/me` answers `saved_schedule`, the state of `Release.Pwa.OfflineSnapshot` on the server, and `ShellReleaseFlagGate` repeats it. Until the server has answered, and with a server that does not say, it is off.
- **Written** each time «Актуальне» has read the classes, also after a booking or a cancellation made on it. **Shown** by `SavedScheduleBlock` under `OfflineStart` (board `OfflineSnapshot`) to one who signed in before and could not be asked about now.
- **Deleted** when the switch is turned off, when nobody is signed in (`OfflineSnapshotEnd`: a sign-out, a session the server refused, a start without one), when another person is found, and when its term is over.
- **Not here.** The one-time offer of the installed site (board `ActualOfferSnapshot`) is not drawn in the app; the switch is in «Безпека».
