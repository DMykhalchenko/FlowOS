# AUD-CRM-012 — Web → CRM layer references (exact)

Method: every file under `src/Web/**` (`.cs`, `.razor`, `.csproj`, excluding `obj/bin`) whose text contains `Modules.CRM.`; layer = the namespace segment after it. 112 files at HEAD `99488a2` (code unchanged since `960ad13`). Rule applied (owner, 2026-10-26): Web → Application is by design; anything else is a finding.

| Class | Files | Verdict |
|---|---|---|
| Application only | 62 | by design |
| + `Domain.ValueObjects` (`ClientId` 141 uses, `ClientOrigin` 36, `ClientStatus` 7) | 37 (2 of them, `BookingStudentNote…`-free: `ClientsTable.razor` and `ClientOriginBackfillJob.cs` have no Application reference) | finding, S3 — forced by the Application API (commands/queries take `ClientId`/`ClientOrigin`; no contracts project) |
| + `Domain.Aggregates` (`Client`) | 5 | finding, S3 — `IClientRepository` returns the aggregate |
| `Domain.Events` (`ClientDataErased`, …) | 2 | finding, S3 — outbox handlers must name the event type; events live in the Domain assembly |
| `Infrastructure.Persistence` outside composition (`CrmDbContext`/`BackfillRun`) | 4 | finding, S2 — Web host runs CRM data jobs through CRM's DbContext, bypassing Application |
| `Infrastructure` in `Program.cs` + `FlowOS.Web.csproj:67-68` (ProjectReference) | 2 | by design — composition root |

## Findings detail

### Infrastructure outside composition (S2)
| File | Layers | Domain ns | Infra ns |
|---|---|---|---|
| `src/Web/FlowOS.Web/CRM/ClientOriginBackfillJob.cs` | Domain, Infrastructure | ValueObjects | Persistence |
| `src/Web/FlowOS.Web/CRM/CrmClientPhoneNormalization.cs` | Infrastructure | — | Persistence |
| `src/Web/FlowOS.Web/MigrationHistoryBackfill.cs` | Infrastructure | — | Persistence |
| `src/Web/FlowOS.Web/Privacy/PersonalDataProjectionBackfillJob.cs` | Infrastructure | — | Persistence |

### Domain.Aggregates (S3)
| File | Layers | Domain ns | Infra ns |
|---|---|---|---|
| `src/Web/FlowOS.Web/Conversations/SendToBookedClient.cs` | Application, Domain | Aggregates, ValueObjects | — |
| `src/Web/FlowOS.Web/Notifications/BookingConfirmedNotificationHandler.cs` | Application, Domain | Aggregates, ValueObjects | — |
| `src/Web/FlowOS.Web/Notifications/BookingHostNotifiedNotificationHandler.cs` | Application, Domain | Aggregates, ValueObjects | — |
| `src/Web/FlowOS.Web/Notifications/BookingParticipantCancellationNotificationHandler.cs` | Application, Domain | Aggregates, ValueObjects | — |
| `src/Web/FlowOS.Web/Notifications/ParticipantReminderSweeper.cs` | Application, Domain | Aggregates, ValueObjects | — |

### Domain.Events (S3)
| File | Layers | Domain ns | Infra ns |
|---|---|---|---|
| `src/Web/FlowOS.Web/Booking/BookingStudentNoteErasureHandlers.cs` | Domain | Events | — |
| `src/Web/FlowOS.Web/Scheduling/OccurrenceRelationBookingHandlers.cs` | Application, Domain | Events, ValueObjects | — |

### Domain.ValueObjects only (S3)
| File | Layers | Domain ns | Infra ns |
|---|---|---|---|
| `src/Web/FlowOS.Web/Attendance/ConductorPhoneAddClient.cs` | Application, Domain | ValueObjects | — |
| `src/Web/FlowOS.Web/Attendance/SelfAttestOnOnlineJoinedHandler.cs` | Application, Domain | ValueObjects | — |
| `src/Web/FlowOS.Web/Attendance/WalkInPaymentClient.cs` | Application, Domain | ValueObjects | — |
| `src/Web/FlowOS.Web/Booking/ClassRosterClient.cs` | Application, Domain | ValueObjects | — |
| `src/Web/FlowOS.Web/Booking/ILinkedClientCommandLookup.cs` | Application, Domain | ValueObjects | — |
| `src/Web/FlowOS.Web/Booking/LinkedClientCommandLookup.cs` | Application, Domain | ValueObjects | — |
| `src/Web/FlowOS.Web/Booking/PublicBookingEndpoints.cs` | Application, Domain | ValueObjects | — |
| `src/Web/FlowOS.Web/Booking/PublicBookingGuestRegisterEndpoints.cs` | Application, Domain | ValueObjects | — |
| `src/Web/FlowOS.Web/Booking/RescheduleClient.cs` | Application, Domain | ValueObjects | — |
| `src/Web/FlowOS.Web/CRM/ClientEndpoints.cs` | Application, Domain | ValueObjects | — |
| `src/Web/FlowOS.Web/CRM/CrmAdminClient.cs` | Application, Domain | ValueObjects | — |
| `src/Web/FlowOS.Web/Components/Pages/Public/BookingPage.razor` | Application, Domain | ValueObjects | — |
| `src/Web/FlowOS.Web/Components/Shared/ClientsTable.razor` | Domain | ValueObjects | — |
| `src/Web/FlowOS.Web/Embed/WidgetBookingClient.cs` | Application, Domain | ValueObjects | — |
| `src/Web/FlowOS.Web/Feed/ClientsFeedSource.cs` | Application, Domain | ValueObjects | — |
| `src/Web/FlowOS.Web/GDPR/GdprEndpoints.cs` | Application, Domain | ValueObjects | — |
| `src/Web/FlowOS.Web/Memberships/MembershipPurchaseClient.cs` | Application, Domain | ValueObjects | — |
| `src/Web/FlowOS.Web/Notifications/AddEmailNudgeOnBookingHandler.cs` | Application, Domain | ValueObjects | — |
| `src/Web/FlowOS.Web/Notifications/AttendanceHostRegisteredParticipantNotificationHandler.cs` | Application, Domain | ValueObjects | — |
| `src/Web/FlowOS.Web/Notifications/BookingHostCancellationNotificationHandler.cs` | Application, Domain | ValueObjects | — |
| `src/Web/FlowOS.Web/Notifications/ClassMovedOnlineNotificationHandler.cs` | Application, Domain | ValueObjects | — |
| `src/Web/FlowOS.Web/Notifications/ClassTermsChangedNotificationHandler.cs` | Application, Domain | ValueObjects | — |
| `src/Web/FlowOS.Web/Notifications/DigestDispatchWorker.cs` | Application, Domain | ValueObjects | — |
| `src/Web/FlowOS.Web/Notifications/EmailNotificationDispatchWorker.cs` | Application, Domain | ValueObjects | — |
| `src/Web/FlowOS.Web/Notifications/NotificationRecipientReach.cs` | Application, Domain | ValueObjects | — |
| `src/Web/FlowOS.Web/Notifications/PaymentHostNotificationHandler.cs` | Application, Domain | ValueObjects | — |
| `src/Web/FlowOS.Web/Notifications/PaymentRefundOwedHostAlertHandler.cs` | Application, Domain | ValueObjects | — |
| `src/Web/FlowOS.Web/Payments/OrderOnBookingConfirmedHandler.cs` | Application, Domain | ValueObjects | — |
| `src/Web/FlowOS.Web/Payments/OrderOnMembershipPurchaseRequestedHandler.cs` | Application, Domain | ValueObjects | — |
| `src/Web/FlowOS.Web/Payments/OverSettledOrderHostAlertHandler.cs` | Application, Domain | ValueObjects | — |
| `src/Web/FlowOS.Web/Payments/PaymentPayerResolver.cs` | Application, Domain | ValueObjects | — |
| `src/Web/FlowOS.Web/People/PeopleClient.cs` | Application, Domain | ValueObjects | — |
| `src/Web/FlowOS.Web/Practitioner/HostPaymentClient.cs` | Application, Domain | ValueObjects | — |
| `src/Web/FlowOS.Web/Privacy/CrmPersonalDataSubjectResolver.cs` | Application, Domain | ValueObjects | — |
| `src/Web/FlowOS.Web/Scheduling/EventDetailClient.cs` | Application, Domain | ValueObjects | — |
| `src/Web/FlowOS.Web/Seeding/DemoStudioClientsScenario.cs` | Application, Domain | ValueObjects | — |
| `src/Web/FlowOS.Web/Telegram/TelegramBookingAdapter.cs` | Application, Domain | ValueObjects | — |

## By design (Application only)

- `src/Web/FlowOS.Web/Account/AccountEndpoints.cs`
- `src/Web/FlowOS.Web/Account/InvitationEndpoints.cs`
- `src/Web/FlowOS.Web/Booking/BookingAdminClient.cs`
- `src/Web/FlowOS.Web/Booking/BookingStudentNoteClient.cs`
- `src/Web/FlowOS.Web/Booking/OnlineJoinClient.cs`
- `src/Web/FlowOS.Web/Booking/PublicBookingGuestName.cs`
- `src/Web/FlowOS.Web/Booking/SlotInstructorBookerCheck.cs`
- `src/Web/FlowOS.Web/Booking/StudentBookingClient.cs`
- `src/Web/FlowOS.Web/Booking/StudentWaitlistClient.cs`
- `src/Web/FlowOS.Web/Booking/WaitlistClient.cs`
- `src/Web/FlowOS.Web/CRM/ClientFeedItem.cs`
- `src/Web/FlowOS.Web/CRM/ClientVisitsClient.cs`
- `src/Web/FlowOS.Web/CRM/PlatformAccountsMergedClientLinkHandler.cs`
- `src/Web/FlowOS.Web/Components/Pages/Admin/Bookings/CreateBookingPage.razor`
- `src/Web/FlowOS.Web/Components/Pages/Admin/Memberships/CreateMembershipPage.razor`
- `src/Web/FlowOS.Web/Components/Pages/Admin/Payments/CheckoutPage.razor`
- `src/Web/FlowOS.Web/Components/Pages/Admin/Shop/PlaceOrderPage.razor`
- `src/Web/FlowOS.Web/Components/Pages/Scheduling/CreateSlotPage.razor`
- `src/Web/FlowOS.Web/Components/Pages/Student/FeedPage.razor`
- `src/Web/FlowOS.Web/Components/Shared/EnrolSheet.razor`
- `src/Web/FlowOS.Web/Components/Shared/EventDetail.razor`
- `src/Web/FlowOS.Web/Components/Shared/FlowClientPicker.razor`
- `src/Web/FlowOS.Web/Components/Shared/JoinWaitlistSheet.razor`
- `src/Web/FlowOS.Web/Components/Shared/RecordPaymentSheet.razor`
- `src/Web/FlowOS.Web/Conversations/ClassCards.cs`
- `src/Web/FlowOS.Web/Conversations/ConversationsClient.cs`
- `src/Web/FlowOS.Web/Feed/TrustReflectionFeedSource.cs`
- `src/Web/FlowOS.Web/Gamification/GamificationAdminClient.cs`
- `src/Web/FlowOS.Web/LearningPaths/EnrollmentClient.cs`
- `src/Web/FlowOS.Web/LearningPaths/LearningPathClient.cs`
- `src/Web/FlowOS.Web/Memberships/MembershipAdminClient.cs`
- `src/Web/FlowOS.Web/Memberships/StudentMembershipClient.cs`
- `src/Web/FlowOS.Web/Notifications/LiqPayPaymentSettledAfterFailureHostAlertHandler.cs`
- `src/Web/FlowOS.Web/Notifications/MessengerNotificationDispatchWorker.cs`
- `src/Web/FlowOS.Web/Notifications/MonobankPaymentCompletedHostNotificationHandler.cs`
- `src/Web/FlowOS.Web/Notifications/MonobankPaymentSettledAfterFailureHostAlertHandler.cs`
- `src/Web/FlowOS.Web/Notifications/NotificationEndpoints.cs`
- `src/Web/FlowOS.Web/Notifications/NotificationsAdminClient.cs`
- `src/Web/FlowOS.Web/Notifications/PaymentAcceptedHostNotificationHandler.cs`
- `src/Web/FlowOS.Web/Notifications/PaymentCompletedHostNotificationHandler.cs`
- `src/Web/FlowOS.Web/Notifications/PaymentRefundOwedNotificationHandler.cs`
- `src/Web/FlowOS.Web/Notifications/PersonalNotificationsClient.cs`
- `src/Web/FlowOS.Web/Notifications/PosChargeCompletedHostNotificationHandler.cs`
- `src/Web/FlowOS.Web/Notifications/TelegramNotificationDispatchWorker.cs`
- `src/Web/FlowOS.Web/Payments/ClassCheckoutClient.cs`
- `src/Web/FlowOS.Web/Payments/OverSettledOrderOnMonobankPaymentCompletedHandler.cs`
- `src/Web/FlowOS.Web/Payments/OverSettledOrderOnPaymentAcceptedHandler.cs`
- `src/Web/FlowOS.Web/Payments/OverSettledOrderOnPaymentCompletedHandler.cs`
- `src/Web/FlowOS.Web/Payments/OverSettledOrderOnPosChargeCompletedHandler.cs`
- `src/Web/FlowOS.Web/Payments/StudentPaymentMethodsClient.cs`
- `src/Web/FlowOS.Web/Relationships/OccurrenceSealedTeacherClientActHandler.cs`
- `src/Web/FlowOS.Web/Scheduling/PractitionerScheduleClient.cs`
- `src/Web/FlowOS.Web/Scheduling/SignUpListClient.cs`
- `src/Web/FlowOS.Web/Seeding/DemoBookableStandScenario.cs`
- `src/Web/FlowOS.Web/Seeding/DemoHostFillingScenario.cs`
- `src/Web/FlowOS.Web/Seeding/DemoLearningPlansScenario.cs`
- `src/Web/FlowOS.Web/Seeding/DemoMembershipConsumptionScenario.cs`
- `src/Web/FlowOS.Web/Seeding/DemoTrialClassScenario.cs`
- `src/Web/FlowOS.Web/Seeding/MockupsScenario.cs`
- `src/Web/FlowOS.Web/Shop/ShopAdminClient.cs`
- `src/Web/FlowOS.Web/Student/TrustReflectionClient.cs`
- `src/Web/FlowOS.Web/Telegram/TelegramContactSharedHandler.cs`
