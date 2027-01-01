# Bare controls inventory — D52-K20 (#10631)

Trace ID: TRC-UI-BARE-CONTROLS-001

Every `.razor` file outside the `Flow*` components that still draws a bare `<button>`, `<input>` (not hidden) or `<textarea>`, as counted by `BareControlGuardTests` (baseline: `tests/Architecture/FlowOS.Tests.Architecture/BareControlBaseline.txt`). The baseline only shrinks; each PR that replaces controls lowers it with `FLOWOS_UPDATE_BARE_CONTROL_BASELINE=1 dotnet test tests/Architecture/FlowOS.Tests.Architecture --filter BareControl` and regenerates this table.

Replacement by control: `<button>` → `FlowButton`; `<input type=text|search|email|tel>` → `FlowInput`; `<input type=number>` → `FlowStepper` (or `FlowInput` where no step); `<input type=checkbox>` → `FlowCheckbox` or `FlowSwitch`; `<input type=radio>` → `FlowRadio`; `<textarea>` → `FlowTextarea`; a label with its hint and error → `FlowField`. A control that is not a person-facing form control (a card or row that is a button, a tile) is decided against its board, not replaced blindly.

Total at the time of writing: 879 buttons, 126 inputs, 16 textareas in 265 files.

| File | Buttons | Inputs | Textareas | Input types | Replacement |
|---|---|---|---|---|---|
| `src/Web/FlowOS.Web/Components/Layout/LandingLayout.razor` | 8 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Account/PhoneClaimPage.razor` | 2 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Account/SignInPage.razor` | 7 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Account/TelegramSignInWaitingPage.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Account/TenantUnavailablePage.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Admin/Bookings/CreateBookingPage.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Admin/Content/EditContentPage.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Admin/Demand/DemandPage.razor` | 2 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Admin/Gamification/GamificationPage.razor` | 2 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Admin/Memberships/EditMembershipPage.razor` | 2 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Admin/Shop/CreateProductPage.razor` | 2 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Admin/Shop/ProductListPage.razor` | 3 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/DeveloperPlatform/ConsentPage.razor` | 3 | 1 | 0 | radio 1 | FlowButton, FlowRadio |
| `src/Web/FlowOS.Web/Components/Pages/Embed/BookingWidgetPage.razor` | 11 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Errors/ForbiddenPage.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Errors/ServerErrorPage.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web.UI/Components/Shared/MeFeedbackBody.razor` | 1 | 2 | 1 | radio 1, checkbox 1 | FlowButton, FlowRadio, FlowCheckbox/FlowSwitch, FlowTextarea |
| `src/Web/FlowOS.Web/Components/Pages/Help/HelpArticleView.razor` | 2 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Help/HelpFrame.razor` | 0 | 1 | 0 | search 1 | FlowInput |
| `src/Web/FlowOS.Web/Components/Pages/Notifications/ChatSearchBar.razor` | 2 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Notifications/ChatSearchField.razor` | 2 | 1 | 0 | search 1 | FlowButton, FlowInput |
| `src/Web/FlowOS.Web/Components/Pages/Notifications/InboxConversation.razor` | 5 | 0 | 1 | — | FlowButton, FlowTextarea |
| `src/Web/FlowOS.Web/Components/Pages/Notifications/InboxMessagesTab.razor` | 0 | 1 | 0 | search 1 | FlowInput |
| `src/Web/FlowOS.Web/Components/Pages/Notifications/NewChatPicker.razor` | 0 | 1 | 0 | search 1 | FlowInput |
| `src/Web/FlowOS.Web/Components/Pages/Notifications/NotificationsPage.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web.UI/Components/Pages/Notifications/EventRow.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web.UI/Components/Pages/Notifications/MyEvents.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Notifications/TeamChatPane.razor` | 5 | 0 | 1 | — | FlowButton, FlowTextarea |
| `src/Web/FlowOS.Web/Components/Pages/Platform/Audit/AuditLogPage.razor` | 2 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Platform/Billing/SubscriptionActionSheet.razor` | 1 | 3 | 0 | number 2, text 1 | FlowButton, FlowStepper, FlowInput |
| `src/Web/FlowOS.Web/Components/Pages/Platform/Billing/SubscriptionDetailPage.razor` | 14 | 1 | 0 | text 1 | FlowButton, FlowInput |
| `src/Web/FlowOS.Web/Components/Pages/Platform/Billing/SubscriptionsPage.razor` | 17 | 10 | 0 | text 9, number 1 | FlowButton, FlowInput, FlowStepper |
| `src/Web/FlowOS.Web/Components/Pages/Platform/Billing/UnansweredCharge.razor` | 2 | 1 | 0 | text 1 | FlowButton, FlowInput |
| `src/Web/FlowOS.Web/Components/Pages/Platform/Conversion/ConversionLeadsPage.razor` | 6 | 2 | 0 | search 1, text 1 | FlowButton, FlowInput |
| `src/Web/FlowOS.Web/Components/Pages/Platform/Feedback/FeedbackQueuePage.razor` | 12 | 2 | 1 | text 2 | FlowButton, FlowInput, FlowTextarea |
| `src/Web/FlowOS.Web/Components/Pages/Platform/Feedback/SupportInboxPage.razor` | 10 | 3 | 1 | search 1, text 2 | FlowButton, FlowInput, FlowTextarea |
| `src/Web/FlowOS.Web/Components/Pages/Platform/Home/PlatformAttentionList.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Platform/Home/PlatformHomePage.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Platform/Integrations/IntegrationsOperabilityPage.razor` | 5 | 1 | 0 | text 1 | FlowButton, FlowInput |
| `src/Web/FlowOS.Web/Components/Pages/Platform/Legal/LegalDocumentEditorPage.razor` | 2 | 2 | 2 | text 2 | FlowButton, FlowInput, FlowTextarea |
| `src/Web/FlowOS.Web/Components/Pages/Platform/Legal/LegalDocumentsPage.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Platform/Metrics/MetricsPage.razor` | 2 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Platform/Notifications/NotificationsOperabilityPage.razor` | 7 | 1 | 0 | text 1 | FlowButton, FlowInput |
| `src/Web/FlowOS.Web/Components/Pages/Platform/Outbox/OutboxSubscriberSheet.razor` | 1 | 1 | 0 | text 1 | FlowButton, FlowInput |
| `src/Web/FlowOS.Web/Components/Pages/Platform/Outbox/StuckOutboxPage.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Platform/Practitioners/CatalogueHideSheet.razor` | 1 | 2 | 0 | text 2 | FlowButton, FlowInput |
| `src/Web/FlowOS.Web/Components/Pages/Platform/Practitioners/OwnDisciplineTakedownSheet.razor` | 1 | 1 | 0 | text 1 | FlowButton, FlowInput |
| `src/Web/FlowOS.Web/Components/Pages/Platform/Practitioners/PractitionersPage.razor` | 5 | 1 | 0 | search 1 | FlowButton, FlowInput |
| `src/Web/FlowOS.Web/Components/Pages/Platform/Privacy/PrivacyRequestsPage.razor` | 9 | 5 | 0 | text 3, number 2 | FlowButton, FlowInput, FlowStepper |
| `src/Web/FlowOS.Web/Components/Pages/Platform/Roles/PlatformRolesPage.razor` | 5 | 1 | 1 | search 1 | FlowButton, FlowInput, FlowTextarea |
| `src/Web/FlowOS.Web/Components/Pages/Platform/Studios/StudioDetailPage.razor` | 12 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Platform/Studios/StudioStatusSheet.razor` | 1 | 2 | 0 | text 2 | FlowButton, FlowInput |
| `src/Web/FlowOS.Web/Components/Pages/Platform/OperatorWriteSheet.razor` | 2 | 1 | 1 | text 1 | FlowButton, FlowInput, FlowTextarea |
| `src/Web/FlowOS.Web/Components/Pages/Platform/Studios/StudiosPage.razor` | 4 | 1 | 0 | search 1 | FlowButton, FlowInput |
| `src/Web/FlowOS.Web/Components/Pages/Platform/Users/AccountControlSheet.razor` | 1 | 1 | 0 | text 1 | FlowButton, FlowInput |
| `src/Web/FlowOS.Web/Components/Pages/Platform/Users/MergeAccountsSheet.razor` | 1 | 1 | 0 | text 1 | FlowButton, FlowInput |
| `src/Web/FlowOS.Web/Components/Pages/Platform/Users/ReleaseEmptyDuplicateSheet.razor` | 1 | 1 | 0 | text 1 | FlowButton, FlowInput |
| `src/Web/FlowOS.Web/Components/Pages/Platform/Users/TelegramBindingRevokeSheet.razor` | 1 | 1 | 0 | text 1 | FlowButton, FlowInput |
| `src/Web/FlowOS.Web/Components/Pages/Platform/Users/UsersPage.razor` | 10 | 1 | 0 | search 1 | FlowButton, FlowInput |
| `src/Web/FlowOS.Web/Components/Pages/Practitioner/BookHallSheet.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Practitioner/CollaborationsPage.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Practitioner/ContentHub/CreatePlatformContentPage.razor` | 4 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Practitioner/ContentHub/EditPlatformContentPage.razor` | 2 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Practitioner/EditProfilePage.razor` | 2 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Practitioner/EnrolPlanSheet.razor` | 2 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Practitioner/FindHallPage.razor` | 10 | 1 | 0 | search 1 | FlowButton, FlowInput |
| `src/Web/FlowOS.Web/Components/Pages/Practitioner/FindSpacePage.razor` | 2 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Practitioner/HallRulesSheet.razor` | 6 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Practitioner/InviteClassSheet.razor` | 2 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Practitioner/PremisesHoursPicker.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Practitioner/PremisesHoursSheet.razor` | 2 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Practitioner/PremisesNearbySheet.razor` | 2 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Practitioner/PremisesOwnConditionSheet.razor` | 2 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Practitioner/PremisesQueueSheet.razor` | 2 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Practitioner/PremisesStepFive.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Practitioner/PremisesStepFour.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Practitioner/PremisesStepThree.razor` | 6 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Practitioner/PremisesStepTwo.razor` | 2 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Practitioner/PremisesUnderNameSheet.razor` | 2 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Practitioner/ProposeHostLeasePage.razor` | 7 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Practitioner/SeekHallSheet.razor` | 6 | 2 | 0 | text 2 | FlowButton, FlowInput |
| `src/Web/FlowOS.Web/Components/Pages/Practitioner/StudentMoreSheet.razor` | 3 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Practitioner/TeacherDemandPage.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Practitioner/TeacherGiftReturnSheet.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Practitioner/TeacherPackagesPage.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Practitioner/TeacherSeekQrPanel.razor` | 2 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Practitioner/TeacherSellSheet.razor` | 2 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Practitioner/TeacherStudentCardPage.razor` | 3 | 0 | 1 | — | FlowButton, FlowTextarea |
| `src/Web/FlowOS.Web/Components/Pages/Practitioner/TeacherStudentsPage.razor` | 4 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Practitioner/VenuesPage.razor` | 8 | 2 | 0 | text 2 | FlowButton, FlowInput |
| `src/Web/FlowOS.Web/Components/Pages/Public/BookedCancelLink.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Public/BookingLinkPage.razor` | 2 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Public/BookingPage.razor` | 21 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web.UI/Components/Pages/Public/ClassesView.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Public/ContentPageView.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Public/ConversionFormPage.razor` | 1 | 4 | 0 | radio 1, text 3 | FlowButton, FlowRadio, FlowInput |
| `src/Web/FlowOS.Web/Components/Pages/Public/DataDeletionPage.razor` | 7 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Public/FeedbackPage.razor` | 1 | 7 | 1 | radio 4, text 1, email 1, checkbox 1 | FlowButton, FlowRadio, FlowInput, FlowCheckbox/FlowSwitch, FlowTextarea |
| `src/Web/FlowOS.Web.UI/Components/Shared/GiftRedeemView.razor` | 2 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Public/HelpIndexPage.razor` | 1 | 1 | 0 | search 1 | FlowButton, FlowInput |
| `src/Web/FlowOS.Web/Components/Pages/Public/MembershipPurchasePage.razor` | 3 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Public/PractitionerDirectoryPage.razor` | 14 | 2 | 0 | search 2 | FlowButton, FlowInput |
| `src/Web/FlowOS.Web/Components/Pages/Public/PractitionerPublicProfilePage.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Public/PractitionerScheduleByDay.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web.UI/Components/Pages/Public/SeekForm.razor` | 14 | 1 | 0 | text 1 | FlowButton, FlowInput |
| `src/Web/FlowOS.Web.UI/Components/Pages/Public/SpaceClassesView.razor` | 5 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Public/StudioRequestSheet.razor` | 2 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Public/TeacherGiftBuyPage.razor` | 2 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Public/VenuelessBookingPage.razor` | 5 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Scheduling/CreateSlotPage.razor` | 2 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Scheduling/EventWizardAudienceRow.razor` | 2 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Scheduling/EventWizardChoiceSheet.razor` | 4 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Scheduling/EventWizardDaysPicker.razor` | 5 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Scheduling/EventWizardPickRow.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Scheduling/EventWizardQuotaIndicator.razor` | 2 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Scheduling/EventWizardReviewStep.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Scheduling/EventWizardWhatStep.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Scheduling/EventWizardWhenStep.razor` | 2 | 1 | 0 | date 1 | FlowButton, FlowInput |
| `src/Web/FlowOS.Web/Components/Pages/Scheduling/EventWizardWhereStep.razor` | 3 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Scheduling/EventWizardWhoStep.razor` | 0 | 1 | 0 | number 1 | FlowStepper |
| `src/Web/FlowOS.Web/Components/Pages/Scheduling/ImportSchedulePage.razor` | 10 | 1 | 0 | text 1 | FlowButton, FlowInput |
| `src/Web/FlowOS.Web/Components/Pages/Settings/PosterPage.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Student/MyMembershipsPage.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/Student/MyPlansPage.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web.UI/Components/Pages/Student/MyTeachersView.razor` | 7 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Pages/WhatsNew/WhatsNewPage.razor` | 5 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/ActionRow.razor` | 2 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/ActualAlarmBanner.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/ActualSoonBanner.razor` | 3 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/AddStudentSheet.razor` | 2 | 3 | 0 | text 3 | FlowButton, FlowInput |
| `src/Web/FlowOS.Web/Components/Shared/AddressMapPicker.razor` | 2 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/AssistRow.razor` | 2 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/AuthLangTheme.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/AuthSubmit.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/BecomeTeacherSheet.razor` | 9 | 2 | 0 | text 2 | FlowButton, FlowInput |
| `src/Web/FlowOS.Web/Components/Shared/CheckMail.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/ClientDetail.razor` | 2 | 1 | 0 | text 1 | FlowButton, FlowInput |
| `src/Web/FlowOS.Web/Components/Shared/ClientImportSheet.razor` | 10 | 3 | 0 | text 3 | FlowButton, FlowInput |
| `src/Web/FlowOS.Web/Components/Shared/ClientMergeSheet.razor` | 1 | 1 | 0 | search 1 | FlowButton, FlowInput |
| `src/Web/FlowOS.Web/Components/Shared/ClientsStats.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/ClientsTable.razor` | 4 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/CollaborationSheet.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/ContentBlockEditor.razor` | 0 | 11 | 0 | text 11 | FlowInput |
| `src/Web/FlowOS.Web/Components/Shared/CookieConsent.razor` | 4 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/CrmClientDetail.razor` | 1 | 0 | 1 | — | FlowButton, FlowTextarea |
| `src/Web/FlowOS.Web/Components/Shared/CrossFeedResultsSheet.razor` | 2 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/DebtDetail.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/DemandGroupPanel.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/DisciplineMultiSelect.razor` | 2 | 2 | 0 | text 1, checkbox 1 | FlowButton, FlowInput, FlowCheckbox/FlowSwitch |
| `src/Web/FlowOS.Web/Components/Shared/EnrolSheet.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/EnrollmentDetail.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/EnrollmentPlanRow.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/EventDeleteDraftRow.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/EventDetail.razor` | 28 | 3 | 0 | text 2, search 1 | FlowButton, FlowInput |
| `src/Web/FlowOS.Web/Components/Shared/EventDuplicateRow.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/EventFollowerView.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/EventOwnerView.razor` | 19 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web.UI/Components/Shared/EventStudentView.razor` | 3 | 1 | 0 | tel 1 | FlowButton, FlowInput |
| `src/Web/FlowOS.Web/Components/Shared/FavoriteRow.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/FindSpaceSheet.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/Gallery.razor` | 2 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/GalleryTileGrid.razor` | 3 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/GiftLinkPanel.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/GuideVideo.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/HostLeaseDetail.razor` | 2 | 1 | 0 | text 1 | FlowButton, FlowInput |
| `src/Web/FlowOS.Web/Components/Shared/InstallPrompt.razor` | 3 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/LauncherSheet.razor` | 4 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/LeaderAddStep.razor` | 1 | 1 | 0 | search 1 | FlowButton, FlowInput |
| `src/Web/FlowOS.Web/Components/Shared/LearningPathEditor.razor` | 5 | 1 | 0 | text 1 | FlowButton, FlowInput |
| `src/Web/FlowOS.Web/Components/Shared/LearningPlanFormSection.razor` | 1 | 2 | 0 | text 1, number 1 | FlowButton, FlowInput, FlowStepper |
| `src/Web/FlowOS.Web/Components/Shared/LearningPlanStudents.razor` | 3 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/LearningProgress.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/MembershipExtendPaySheet.razor` | 3 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/MembershipExtendSheet.razor` | 2 | 1 | 0 | text 1 | FlowButton, FlowInput |
| `src/Web/FlowOS.Web/Components/Shared/MembershipIssueSheet.razor` | 6 | 1 | 0 | text 1 | FlowButton, FlowInput |
| `src/Web/FlowOS.Web/Components/Shared/MembershipsExpiring.razor` | 2 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/MenuSearch.razor` | 4 | 1 | 0 | search 1 | FlowButton, FlowInput |
| `src/Web/FlowOS.Web.UI/Components/Shared/MyPaymentsBody.razor` | 3 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web.UI/Components/Shared/MySeekRequestsBody.razor` | 2 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web.UI/Components/Shared/NeedsActionRow.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/OfferHallSheet.razor` | 2 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/OgImagePicker.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/OlderDebtsFold.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/OptionPicker.razor` | 13 | 2 | 0 | search 2 | FlowButton, FlowInput |
| `src/Web/FlowOS.Web/Components/Shared/OverviewBody.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/OverviewFrame.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web.UI/Components/Shared/PlanOfferView.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web.UI/Components/Shared/PlanGiftState.razor` | 2 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web.UI/Components/Shared/PlanGiftPurchase.razor` | 2 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web.UI/Components/Shared/PlanPurchase.razor` | 2 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web.UI/Components/Shared/PurchaseShell.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web.UI/Components/Shared/PurchaseWays.razor` | 2 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/PanelStepChrome.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/PasskeyPrompt.razor` | 2 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/PayLinkSheet.razor` | 6 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/PayWaySheet.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/PaymentDetail.razor` | 3 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/PhoneCodeResend.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/PlaceSuggestField.razor` | 2 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/PractitionerDetail.razor` | 3 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/ProposeSessionSheet.razor` | 7 | 1 | 0 | search 1 | FlowButton, FlowInput |
| `src/Web/FlowOS.Web/Components/Shared/PublicBackButton.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/PublicDeskFrame.razor` | 2 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/PublicHero.razor` | 4 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/PublicLearningPlans.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/PushAskSheet.razor` | 2 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/PushHowToSheet.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/QuickAddInstructorSheet.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/RecordPaymentSheet.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/RentChargeDetail.razor` | 0 | 1 | 0 | text 1 | FlowInput |
| `src/Web/FlowOS.Web/Components/Shared/RequestNoteField.razor` | 0 | 0 | 1 | — | FlowTextarea |
| `src/Web/FlowOS.Web/Components/Shared/ResetLink.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/RewardRuleSheet.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/SeekTeacherSheet.razor` | 2 | 1 | 0 | text 1 | FlowButton, FlowInput |
| `src/Web/FlowOS.Web/Components/Shared/Settings/AccessInviteSheet.razor` | 0 | 1 | 0 | email 1 | FlowInput |
| `src/Web/FlowOS.Web/Components/Shared/Settings/AccessSettingsBody.razor` | 2 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/Settings/AlarmSourceSettingsBody.razor` | 3 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/Settings/AppearanceSettingsBody.razor` | 2 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/Settings/BookingWidgetSettings.razor` | 9 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/Settings/IcalFeedRows.razor` | 4 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/Settings/InstructorsSettingsBody.razor` | 6 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/Settings/IntegrationsSettingsBody.razor` | 4 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/Settings/LeaderDetailFrame.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/Settings/LeaderInviteSheet.razor` | 1 | 1 | 0 | search 1 | FlowButton, FlowInput |
| `src/Web/FlowOS.Web/Components/Shared/Settings/LeaderRemoveSheet.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/Settings/LeaderSheet.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/Settings/LeadersSeekBlock.razor` | 4 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/Settings/LearningPathsSettingsBody.razor` | 2 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/Settings/MessengerSettingsBody.razor` | 2 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/Settings/MyTeacherShareSheet.razor` | 3 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/Settings/MyTeachersSettingsBody.razor` | 2 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/Settings/NotificationsSettingsBody.razor` | 15 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/Settings/PaymentsCashAndRefundGroup.razor` | 3 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/Settings/PaymentsSettingsBody.razor` | 6 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/Settings/PeopleSettingsBody.razor` | 3 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/Settings/PersonalInfoSettingsBody.razor` | 3 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/Settings/PlanComparisonBody.razor` | 2 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web.UI/Components/Shared/Settings/PrivacyConfirm.razor` | 2 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web.UI/Components/Shared/Settings/PrivacyCorrectionSheet.razor` | 1 | 0 | 1 | — | FlowButton, FlowTextarea |
| `src/Web/FlowOS.Web.UI/Components/Shared/Settings/PrivacyRow.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/Settings/ProfileChecklistSheet.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/Settings/ProfileGalleryEditBody.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/Settings/PublicCalendarFeedSettingsBody.razor` | 4 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/Settings/PushDeviceRow.razor` | 2 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/Settings/SecurityEmailChangeSheet.razor` | 2 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/Settings/SecuritySettingsBody.razor` | 12 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/Settings/SocialLinksSettings.razor` | 2 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/Settings/SpaceAccentBlock.razor` | 1 | 1 | 0 | color 1 | FlowButton, FlowInput |
| `src/Web/FlowOS.Web/Components/Shared/Settings/SpaceAddressSheet.razor` | 4 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/Settings/SpaceDisciplinesBoard.razor` | 3 | 1 | 0 | search 1 | FlowButton, FlowInput |
| `src/Web/FlowOS.Web/Components/Shared/Settings/StoredPaymentMethodsBody.razor` | 3 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/Settings/StudentDisciplinesBoard.razor` | 2 | 1 | 0 | search 1 | FlowButton, FlowInput |
| `src/Web/FlowOS.Web/Components/Shared/Settings/StudioSettingsBody.razor` | 12 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/Settings/SubscriptionSettingsBody.razor` | 6 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/Settings/TeachInstagramSheet.razor` | 2 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/Settings/TeachZoomSheet.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/Settings/TeacherDisciplinesBoard.razor` | 14 | 4 | 0 | search 1, number 1, text 2 | FlowButton, FlowInput, FlowStepper |
| `src/Web/FlowOS.Web/Components/Shared/Settings/TeacherPaymentRulesGroup.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/Settings/TelegramSettingsBody.razor` | 8 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/Settings/VisibilityChecklistSheet.razor` | 2 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/SettingsGroupList.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/ShopIssueSheet.razor` | 3 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/ShortSheetRow.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/SignInWaysSheet.razor` | 7 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/SocialLinks.razor` | 3 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/SpaceHallsView.razor` | 4 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/SubstitutionHostSheet.razor` | 3 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/TeacherGiftSaleDetail.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/TeacherSaleDetail.razor` | 1 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/TemplatesPanel.razor` | 4 | 1 | 1 | text 1 | FlowButton, FlowInput, FlowTextarea |
| `src/Web/FlowOS.Web.UI/Components/Shared/TrustReflectionSheet.razor` | 7 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/WhenChips.razor` | 2 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/WhoCameList.razor` | 3 | 0 | 0 | — | FlowButton |
| `src/Web/FlowOS.Web/Components/Shared/WriteToBookedStep.razor` | 1 | 0 | 1 | — | FlowButton, FlowTextarea |
