# Disabled submit keys — the audit (#7652, D45-V3, DEC-348)

Trace ID: TRC-UI-FORMS-AUDIT-001

The audit of every `disabled="@…"` and `Disabled="@…"` in `src/Web/**/*.razor`, taken on 2026-12-13 from `main`. DEC-348 item 2 counted 95 on 2026-10-13 (13 + 82); the same search finds **478** now, the number moved as the Web layer grew, so this table is of the 478, not of the 95.

**The rule (D45-V3, ratified):** the submit key of a form is always active; pressed with errors it moves focus to the first invalid field and, from two errors, a summary names them (`FlowFormSummary`). A key stays disabled only for **no right, over a limit, outside the time**, and while the action **runs** («виконується», D41-S5) — never for an invalid or incomplete form.

## Count by decision

| Decision | Sites | What it means |
|---|---|---|
| Keep — in progress | 275 | disabled only while the action runs; in 97 files, listed at the end |
| Keep — state | 143 | no right, a limit, outside the time, an unavailable option, a list edge, a countdown; the reason is shown in words |
| Keep — composer | 2 | the send key of a chat composer: an empty message is nothing to send, not a form with errors (the default taken here; the owner may overrule it on #7652) |
| **Change** | 58 | a submit or confirm key disabled for an incomplete or invalid form → always active, the error under the field and the focus on it; in the layers below |

## Layers of the change

| Layer | Where | Sites | State |
|---|---|---|---|
| 1/4 | this table | — | this PR |
| 2/4 | `Pages/Platform/**` — the operator sheets and pages that ask for a reason | 35 | done — board `PlatformReasonMissing`; the key is active, the error `Platform.Reason.Missing` stands under the reason field (`FlowFieldError`) and the focus goes to it. Keys that also wait on a rule stay inactive for that rule: the lock kind (`AccountControlSheet`), the missing locales (`LegalDocumentEditorPage`), a subject not yet chosen or periods out of range (`SubscriptionsPage` grant Pro), all steps done (`PrivacyRequestsPage` execute) |
| 3/4 | `Shared/Settings/**` and the teacher disciplines board | 12 | done (#7652, board `SettingsFieldMissing`) |
| 4/4 | public, wizard and practitioner forms | 9 | done (#7652, board `FormsFieldMissing`); two sites moved to *Keep* — `Closes #7652` |

## Change — the keys to make always active

| File:line | Expression | Layer | Decision |
|---|---|---|---|
| `Pages/Platform/Billing/SubscriptionActionSheet.razor:63` | `(!CanConfirm)` | 2/4 | always active; the missing or invalid field gets its error and the focus |
| `Pages/Platform/Billing/SubscriptionsPage.razor:161` | `(_isMutating \|\| !GrantProReady)` | 2/4 | always active; the missing or invalid field gets its error and the focus |
| `Pages/Platform/Billing/SubscriptionsPage.razor:484` | `(_isMutating \|\| !ReasonGiven(_removeReason))` | 2/4 | always active; the missing or invalid field gets its error and the focus |
| `Pages/Platform/Billing/SubscriptionsPage.razor:517` | `(_isMutating \|\| !ReasonGiven(_confirmReason))` | 2/4 | always active; the missing or invalid field gets its error and the focus |
| `Pages/Platform/Conversion/ConversionLeadsPage.razor:190` | `(_busy \|\| NoReason(lead.Id))` | 2/4 | always active; the missing or invalid field gets its error and the focus |
| `Pages/Platform/Conversion/ConversionLeadsPage.razor:240` | `(!CanReveal(lead) \|\| _busy \|\| NoReason(lead.Id))` | 2/4 | always active; the missing or invalid field gets its error and the focus |
| `Pages/Platform/Conversion/ConversionLeadsPage.razor:243` | `(!open \|\| _busy \|\| NoReason(lead.Id))` | 2/4 | always active; the missing or invalid field gets its error and the focus |
| `Pages/Platform/Feedback/FeedbackQueuePage.razor:190` | `(IsMutating(row.Id) \|\| NoReason(row.Id))` | 2/4 | always active; the missing or invalid field gets its error and the focus |
| `Pages/Platform/Feedback/FeedbackQueuePage.razor:215` | `(IsMutating(row.Id) \|\| NoReason(row.Id) \|\| string.IsNullOrWhiteSpace(_replyDraft))` | 2/4 | always active; the missing or invalid field gets its error and the focus |
| `Pages/Platform/Feedback/FeedbackQueuePage.razor:222` | `(IsMutating(row.Id) \|\| NoReason(row.Id))` | 2/4 | always active; the missing or invalid field gets its error and the focus |
| `Pages/Platform/Feedback/FeedbackQueuePage.razor:229` | `(IsMutating(row.Id) \|\| NoReason(row.Id))` | 2/4 | always active; the missing or invalid field gets its error and the focus |
| `Pages/Platform/Feedback/FeedbackQueuePage.razor:233` | `(IsMutating(row.Id) \|\| NoReason(row.Id))` | 2/4 | always active; the missing or invalid field gets its error and the focus |
| `Pages/Platform/Feedback/FeedbackQueuePage.razor:240` | `(IsMutating(row.Id) \|\| NoReason(row.Id))` | 2/4 | always active; the missing or invalid field gets its error and the focus |
| `Pages/Platform/Feedback/SupportInboxPage.razor:204` | `(_busy \|\| NoReason)` | 2/4 | always active; the missing or invalid field gets its error and the focus |
| `Pages/Platform/Feedback/SupportInboxPage.razor:214` | `(_busy \|\| NoReason \|\| string.IsNullOrWhiteSpace(_replyDraft))` | 2/4 | always active; the missing or invalid field gets its error and the focus |
| `Pages/Platform/Feedback/SupportInboxPage.razor:219` | `(_busy \|\| NoReason)` | 2/4 | always active; the missing or invalid field gets its error and the focus |
| `Pages/Platform/Feedback/SupportInboxPage.razor:231` | `(_busy \|\| NoReason)` | 2/4 | always active; the missing or invalid field gets its error and the focus |
| `Pages/Platform/Integrations/IntegrationsOperabilityPage.razor:286` | `(_acting \|\| !ReasonLongEnough)` | 2/4 | always active; the missing or invalid field gets its error and the focus |
| `Pages/Platform/Legal/LegalDocumentEditorPage.razor:187` | `(_isMutating \|\| string.IsNullOrWhiteSpace(_reason) \|\| MissingLocales().Count > 0)` | 2/4 | always active; the missing or invalid field gets its error and the focus |
| `Pages/Platform/Notifications/NotificationsOperabilityPage.razor:168` | `(_busy \|\| p.WillRetry \|\| NoReason \|\| !CanRetry(p))` | 2/4 | always active; the missing or invalid field gets its error and the focus |
| `Pages/Platform/Notifications/NotificationsOperabilityPage.razor:171` | `(_busy \|\| p.WillRetry \|\| NoReason)` | 2/4 | always active; the missing or invalid field gets its error and the focus |
| `Pages/Platform/Outbox/OutboxSubscriberSheet.razor:51` | `(Busy \|\| !ReasonGiven)` | 2/4 | always active; the missing or invalid field gets its error and the focus |
| `Pages/Platform/Practitioners/CatalogueHideSheet.razor:46` | `(!CanConfirm)` | 2/4 | always active; the missing or invalid field gets its error and the focus |
| `Pages/Platform/Practitioners/OwnDisciplineTakedownSheet.razor:35` | `(!CanConfirm)` | 2/4 | always active; the missing or invalid field gets its error and the focus |
| `Pages/Platform/Privacy/PrivacyRequestsPage.razor:226` | `(_isMutating \|\| NoStepReason(row.Id))` | 2/4 | always active; the missing or invalid field gets its error and the focus |
| `Pages/Platform/Privacy/PrivacyRequestsPage.razor:280` | `(_isMutating \|\| !StepsAllDone(row) \|\| NoStepReason(row.Id))` | 2/4 | always active; the missing or invalid field gets its error and the focus |
| `Pages/Platform/Privacy/PrivacyRequestsPage.razor:294` | `(_isMutating \|\| string.IsNullOrWhiteSpace(_note))` | 2/4 | always active; the missing or invalid field gets its error and the focus |
| `Pages/Platform/Privacy/PrivacyRequestsPage.razor:303` | `(_isMutating \|\| string.IsNullOrWhiteSpace(_note))` | 2/4 | always active; the missing or invalid field gets its error and the focus |
| `Pages/Platform/Roles/PlatformRolesPage.razor:167` | `(_busy \|\| string.IsNullOrWhiteSpace(_reason))` | 2/4 | always active; the missing or invalid field gets its error and the focus |
| `Pages/Platform/Studios/StudioStatusSheet.razor:52` | `(!CanConfirm)` | 2/4 | always active; the missing or invalid field gets its error and the focus |
| `Pages/Platform/OperatorWriteSheet.razor:49` | `(!CanSend)` | 2/4 | always active; the missing or invalid field gets its error and the focus |
| `Pages/Platform/Users/AccountControlSheet.razor:72` | `(!CanConfirm)` | 2/4 | always active; the missing or invalid field gets its error and the focus |
| `Pages/Platform/Users/MergeAccountsSheet.razor:40` | `(!CanConfirm)` | 2/4 | always active; the missing or invalid field gets its error and the focus |
| `Pages/Platform/Users/ReleaseEmptyDuplicateSheet.razor:43` | `(!CanConfirm)` | 2/4 | always active; the missing or invalid field gets its error and the focus |
| `Pages/Platform/Users/TelegramBindingRevokeSheet.razor:31` | `(!CanConfirm)` | 2/4 | always active; the missing or invalid field gets its error and the focus |
| `Shared/Settings/NotificationsSettingsBody.razor:255` | `(row.Busy \|\| string.IsNullOrWhiteSpace(row.TelegramCode))` | 3/4 | always active; the missing or invalid field gets its error and the focus |
| `Shared/Settings/PaymentsSettingsBody.razor:144` | `(row.IsBusy \|\| string.IsNullOrWhiteSpace(row.PayoutMaskedInput))` | 3/4 | always active; the missing or invalid field gets its error and the focus |
| `Shared/Settings/PaymentsSettingsBody.razor:170` | `(row.IsBusy \|\| !CredentialComplete(provider, row))` | 3/4 | always active; the missing or invalid field gets its error and the focus |
| `Shared/Settings/PaymentsSettingsBody.razor:213` | `(row.IsBusy \|\| !CredentialComplete(provider, row))` | 3/4 | always active; the missing or invalid field gets its error and the focus |
| `Shared/Settings/PaymentsSettingsBody.razor:303` | `(row.IsBusy \|\| string.IsNullOrWhiteSpace(row.PayoutMaskedInput))` | 3/4 | always active; the missing or invalid field gets its error and the focus |
| `Shared/Settings/PaymentsSettingsBody.razor:329` | `(row.IsBusy \|\| !CredentialComplete(provider, row))` | 3/4 | always active; the missing or invalid field gets its error and the focus |
| `Shared/Settings/PaymentsSettingsBody.razor:370` | `(row.IsBusy \|\| !CredentialComplete(provider, row))` | 3/4 | always active; the missing or invalid field gets its error and the focus |
| `Shared/Settings/PrivacyCorrectionSheet.razor:35` | `(!CanSend)` | 3/4 | always active; the missing or invalid field gets its error and the focus |
| `Shared/Settings/SpaceBookingSettingsBody.razor:93` | `(_trialBusy \|\| (_trialValue == TrialDiscounted && !TrialPriceValid))` | 3/4 | always active; the missing or invalid field gets its error and the focus |
| `Shared/Settings/SubscriptionSettingsBody.razor:223` | `(_savingSigner \|\| string.IsNullOrWhiteSpace(_signerFullName) \|\| _signerRole is null)` | 3/4 | always active; the missing or invalid field gets its error and the focus |
| `Shared/Settings/TeacherDisciplinesBoard.razor:171` | `(Mine.Count == 0 \|\| _busy)` | 3/4 | always active; the missing or invalid field gets its error and the focus |
| `Shared/Settings/TeacherDisciplinesBoard.razor:226` | `(string.IsNullOrWhiteSpace(_ownName) \|\| _ownDirection is null \|\| _busy)` | 3/4 | always active; the missing or invalid field gets its error and the focus |
| `Pages/Admin/Shop/PlaceOrderPage.razor:91` | `(!CanSubmit \|\| _isLoading)` | 4/4 done | always active; the missing or invalid field gets its error and the focus |
| `Pages/Practitioner/PremisesHoursSheet.razor:26` | `(!Valid)` | 4/4 done | always active; the missing or invalid field gets its error and the focus |
| `Pages/Practitioner/PremisesNearbySheet.razor:28` | `(!Valid)` | 4/4 done | always active; the missing or invalid field gets its error and the focus |
| `Pages/Practitioner/PremisesOwnConditionSheet.razor:33` | `(!CanAdd)` | 4/4 done | always active; the missing or invalid field gets its error and the focus |
| `Pages/Public/BookingPage.razor:766` | `(_isSubmitting \|\| !CanConfirm)` | 4/4 done | always active; the missing or invalid field gets its error and the focus |
| `Pages/Public/SeekForm.razor:212` (library) | `(_busy \|\| !_state.IsCompleteFor(target.Kind))` | 4/4 done | always active; the missing or invalid field gets its error and the focus |
| `Pages/Public/StudioRequestSheet.razor:81` | `(_busy \|\| !CanSend)` | 4/4 done | always active; the missing or invalid field gets its error and the focus |
| `Shared/BecomeTeacherSheet.razor:138` | `(!CanSubmit)` | 4/4 done | always active; the missing or invalid field gets its error and the focus |
| `Shared/QuickAddInstructorSheet.razor:39` | `(_busy \|\| string.IsNullOrWhiteSpace(_name))` | 4/4 done | always active; the missing or invalid field gets its error and the focus |

## Keep — a list edge or bound

| File:line | Expression | Why it stays |
|---|---|---|
| `Pages/Notifications/ChatSearchBar.razor:18` | `(!CanGoOlder)` | a state of the control, not the validity of a form |
| `Pages/Notifications/ChatSearchBar.razor:21` | `(!CanGoNewer)` | a state of the control, not the validity of a form |
| `Pages/Scheduling/EventWizardDaysPicker.razor:49` | `(!CanGoBack)` | a state of the control, not the validity of a form |
| `Shared/FlowStepper.razor:6` | `(!CanDecrease)` | a state of the control, not the validity of a form |
| `Shared/FlowStepper.razor:10` | `(!CanIncrease)` | a state of the control, not the validity of a form |
| `Pages/Practitioner/PremisesStepFive.razor:87` | `(Candidates.Count == 0)` | a picker with no option to choose, not a form error |
| `Pages/Practitioner/VenuesPage.razor:221` | `string.IsNullOrWhiteSpace(_tagInput)` | an empty tag is not a form error: the add key has nothing to add |

## Keep — composer

| File:line | Expression | Why it stays |
|---|---|---|
| `Pages/Notifications/InboxConversation.razor:169` | `(_sending \|\| string.IsNullOrWhiteSpace(_draft))` | an empty message is not a form error |
| `Pages/Notifications/TeamChatPane.razor:152` | `(_sending \|\| string.IsNullOrWhiteSpace(_draft))` | an empty message is not a form error |

## Keep — state

| File:line | Expression | Why it stays |
|---|---|---|
| `Pages/Account/SignInPage.razor:220` | `(ResendSecondsLeft > 0)` | a resend countdown — outside the time |
| `Pages/Admin/Shop/ProductListPage.razor:74` | `(_issuing == row.OrderId)` | a state of the control, not the validity of a form |
| `Pages/Embed/BookingWidgetPage.razor:212` | `(!has)` | the option is unavailable — the reason is shown in words (D41-S4) |
| `Pages/Embed/BookingWidgetPage.razor:291` | `(_busy \|\| CodeLocked)` | locked by a rule or a state of the record |
| `Pages/Notifications/NotificationsPage.razor:46` | `_isMarkingRead` | «виконується» — an action in progress (D41-S5) |
| `Pages/Platform/Billing/UnansweredCharge.razor:58` | `Blocked` | locked by a rule or a state of the record |
| `Pages/Platform/Billing/UnansweredCharge.razor:59` | `Blocked` | locked by a rule or a state of the record |
| `Pages/Platform/Feedback/FeedbackQueuePage.razor:194` | `IsMutating(row.Id)` | «виконується» — an action in progress (D41-S5) |
| `Pages/Platform/Feedback/FeedbackQueuePage.razor:247` | `IsMutating(row.Id)` | «виконується» — an action in progress (D41-S5) |
| `Pages/Platform/Notifications/NotificationsOperabilityPage.razor:143` | `(_busy \|\| p.WillRetry)` | the item is already being retried |
| `Pages/Platform/Roles/PlatformRolesPage.razor:83` | `(lastOwner \|\| _busy)` | the last owner cannot be removed — a rule |
| `Pages/Platform/Users/UsersPage.razor:695` | `_controlBusy` | «виконується» — an action in progress (D41-S5) |
| `Pages/Platform/Users/UsersPage.razor:703` | `(_controlBusy \|\| lockRefusal is not null)` | a refusal of the domain, already read and shown |
| `Pages/Platform/Users/UsersPage.razor:709` | `_controlBusy` | «виконується» — an action in progress (D41-S5) |
| `Pages/Platform/Users/UsersPage.razor:712` | `_controlBusy` | «виконується» — an action in progress (D41-S5) |
| `Pages/Platform/Users/UsersPage.razor:716` | `_controlBusy` | «виконується» — an action in progress (D41-S5) |
| `Pages/Platform/Users/UsersPage.razor:741` | `_telegramRevokeBusy` | «виконується» — an action in progress (D41-S5) |
| `Pages/Platform/Users/UsersPage.razor:751` | `(_releaseBusy \|\| releaseRefusal is not null)` | a refusal of the domain, already read and shown |
| `Pages/Platform/Users/UsersPage.razor:765` | `(_mergeBusy \|\| refusal is not null)` | a refusal of the domain, already read and shown |
| `Pages/Practitioner/BookHallSheet.razor:31` | `(_busy \|\| _outcome is not null)` | the action is already done or pending |
| `Pages/Practitioner/BookHallSheet.razor:45` | `(_busy \|\| _outcome is not null)` | the action is already done or pending |
| `Pages/Practitioner/EnrolPlanSheet.razor:42` | `(plan.AlreadyOn ?` | the action is already done or pending |
| `Pages/Practitioner/FindSpacePage.razor:182` | `_actionBusy` | «виконується» — an action in progress (D41-S5) |
| `Pages/Practitioner/InviteClassSheet.razor:41` | `(off ?` | a state of the control, not the validity of a form |
| `Pages/Practitioner/PremisesUnderNameSheet.razor:26` | `(full ?` | a state of the control, not the validity of a form |
| `Pages/Practitioner/TeacherStudentCardPage.razor:72` | `_askBusy` | «виконується» — an action in progress (D41-S5) |
| `Pages/Public/BookingPage.razor:330` | `GuestCodeLocked` | locked by a rule or a state of the record |
| `Pages/Public/BookingPage.razor:354` | `(_guestSending \|\| GuestCodeLocked)` | locked by a rule or a state of the record |
| `Pages/Public/BookingPage.razor:1136` | `_queueJoining` | «виконується» — an action in progress (D41-S5) |
| `Shared/GiftRedeemView.razor:37` (in `FlowOS.Web.UI`) | `Busy` | a state of the control, not the validity of a form |
| `Shared/GiftRedeemView.razor:69` (in `FlowOS.Web.UI`) | `Busy` | a state of the control, not the validity of a form |
| `Pages/Public/MembershipPurchasePage.razor:103` | `(_isSubmitting \|\| _context is { IsBookingOpen: false })` | outside the time (booking closed or a past day) |
| `Pages/Public/MembershipPurchasePage.razor:155` | `(_isSubmitting \|\| _context is { IsBookingOpen: false })` | outside the time (booking closed or a past day) |
| `Pages/Public/PractitionerPublicProfilePage.razor:493` | `_publishing` | a state of the control, not the validity of a form |
| `Pages/Public/StudioClassesPage.razor:333` | `(count == 0)` | a state of the control, not the validity of a form |
| `Pages/Public/VenuelessBookingPage.razor:161` | `GuestCodeLocked` | locked by a rule or a state of the record |
| `Pages/Public/VenuelessBookingPage.razor:169` | `_isBooking` | «виконується» — an action in progress (D41-S5) |
| `Pages/Scheduling/EventWizardDaysPicker.razor:75` | `past` | outside the time (booking closed or a past day) |
| `Pages/Scheduling/EventWizardWhenStep.razor:27` | `(d < Today)` | outside the time (booking closed or a past day) |
| `Pages/Scheduling/EventWizardWhereStep.razor:409` | `(!covers)` | the option is unavailable — the reason is shown in words (D41-S4) |
| `Shared/ActionRow.razor:20` | `(!k.Enabled)` | the option is unavailable — the reason is shown in words (D41-S4) |
| `Shared/CheckMail.razor:33` | `(SecondsLeft > 0)` | a resend countdown — outside the time |
| `Shared/ContentBlockEditor.razor:13` | `(Disabled \|\| idx == 0)` | a list edge — nothing to move |
| `Shared/ContentBlockEditor.razor:16` | `(Disabled \|\| idx == Blocks.Count - 1)` | a list edge — nothing to move |
| `Shared/DisciplineMultiSelect.razor:79` | `disabled` | a state of the control, not the validity of a form |
| `Shared/EnrollmentDetail.razor:88` | `(_completingStepId == step.StepId \|\| CurrentStatus !=` | «виконується» — an action in progress (D41-S5) |
| `Shared/EventDetail.razor:921` | `(!PayMethodEnabled(PayMethod.Qr))` | the option is unavailable — the reason is shown in words (D41-S4) |
| `Shared/EventDetail.razor:928` | `(!PayMethodEnabled(PayMethod.Terminal))` | the option is unavailable — the reason is shown in words (D41-S4) |
| `Shared/EventDetail.razor:933` | `(!PayMethodEnabled(PayMethod.Cash))` | the option is unavailable — the reason is shown in words (D41-S4) |
| `Shared/EventDetail.razor:1260` | `_conductBusy` | «виконується» — an action in progress (D41-S5) |
| `Shared/EventDetail.razor:1283` | `_conductBusy` | «виконується» — an action in progress (D41-S5) |
| `Shared/EventDetail.razor:1284` | `_conductBusy` | «виконується» — an action in progress (D41-S5) |
| `Shared/EventDetail.razor:1327` | `_conductBusy` | «виконується» — an action in progress (D41-S5) |
| `Shared/EventDetail.razor:1354` | `_conductBusy` | «виконується» — an action in progress (D41-S5) |
| `Shared/EventDetail.razor:1370` | `_conductBusy` | «виконується» — an action in progress (D41-S5) |
| `Shared/EventDetail.razor:1377` | `_conductBusy` | «виконується» — an action in progress (D41-S5) |
| `Shared/EventOwnerView.razor:189` | `(Busy \|\| AddRefusal is not null)` | a refusal of the domain, already read and shown |
| `Shared/FlowCalendar.razor:96` | `(!_hoursOwn)` | a state of the control, not the validity of a form |
| `Shared/FlowCalendar.razor:97` | `(!_hoursOwn)` | a state of the control, not the validity of a form |
| `Shared/FlowCalendar.razor:247` | `(disabled ?` | the control already shows the current choice or is switched off by its parent |
| `Shared/FlowDateTimeField.razor:79` | `(MinDate is { } m && cd < m)` | outside the time (booking closed or a past day) |
| `Shared/FlowDateTimeField.razor:107` | `belowMin` | outside the time (booking closed or a past day) |
| `Shared/FlowDock.razor:34` | `(IsLocked ?` | locked by a rule or a state of the record |
| `Shared/FlowDock.razor:96` | `(IsLocked \|\| SheetUp)` | locked by a rule or a state of the record |
| `Shared/FlowDock.razor:109` | `(IsLocked \|\| MenuOpen \|\| !HasActionsKey)` | locked by a rule or a state of the record |
| `Shared/FlowDock.razor:152` | `(c.Unavailable is not null)` | the option is unavailable — the reason is shown in words (D41-S4) |
| `Shared/FlowDock.razor:180` | `run.Disabled` | the option is unavailable — the reason is shown in words (D41-S4) |
| `Shared/FlowFilter.razor:20` | `(category.Unavailable is not null)` | the option is unavailable — the reason is shown in words (D41-S4) |
| `Shared/FlowHeadActions.razor:24` | `a.Disabled` | the option is unavailable — the reason is shown in words (D41-S4) |
| `Shared/FlowLanguageSwitcher.razor:21` | `(lang == Current)` | the control already shows the current choice or is switched off by its parent |
| `Shared/FlowSegmented.razor:28` | `locked` | locked by a rule or a state of the record |
| `Shared/FlowTimeField.razor:69` | `(state == TimeChipState.Busy ?` | «виконується» — an action in progress (D41-S5) |
| `Shared/FlowTimeField.razor:118` | `(state == TimeChipState.Busy ?` | «виконується» — an action in progress (D41-S5) |
| `Shared/FlowUpload.razor:19` | `(...)` | a state of the control, not the validity of a form |
| `Shared/FlowUpload.razor:45` | `(Disabled ?` | the control already shows the current choice or is switched off by its parent |
| `Shared/FlowUpload.razor:161` | `_applying` | a state of the control, not the validity of a form |
| `Shared/Gallery.razor:30` | `IsDrumBusy` | «виконується» — an action in progress (D41-S5) |
| `Shared/Gallery.razor:42` | `IsDrumBusy` | «виконується» — an action in progress (D41-S5) |
| `Shared/LearningPathEditor.razor:95` | `(_pathId is not null)` | the action is already done or pending |
| `Shared/LearningPathEditor.razor:199` | `(_isMutating \|\| idx == 0)` | a list edge — nothing to move |
| `Shared/LearningPathEditor.razor:201` | `(_isMutating \|\| idx == _steps.Count - 1)` | a list edge — nothing to move |
| `Shared/LearningPlanNewFields.razor:9` | `(Disabled \|\| FormLocked)` | locked by a rule or a state of the record |
| `Shared/LearningPlanNewFields.razor:12` | `(Disabled \|\| FormLocked)` | locked by a rule or a state of the record |
| `Shared/MyPaymentsBody.razor:83` | `_moreBusy` | «виконується» — an action in progress (D41-S5) |
| `Shared/OfferHallSheet.razor:25` | `hall.Offered` | the action is already done or pending |
| `Shared/OptionPicker.razor:72` | `(Disabled ?` | the control already shows the current choice or is switched off by its parent |
| `Shared/PasskeyPrompt.razor:24` | `_dismissing` | «виконується» — an action in progress (D41-S5) |
| `Shared/PayWaySheet.razor:19` | `(choice.UnavailableReason is null ?` | the option is unavailable — the reason is shown in words (D41-S4) |
| `Shared/PhoneCodeResend.razor:13` | `(Disabled \|\| _secondsLeft > 0)` | a resend countdown — outside the time |
| `Shared/PublicDeskFrame.razor:138` | `FavoriteBusy` | «виконується» — an action in progress (D41-S5) |
| `Shared/PublicHero.razor:126` | `FavoriteBusy` | «виконується» — an action in progress (D41-S5) |
| `Shared/PushAskSheet.razor:26` | `(_state ==` | the action is already done or pending |
| `Shared/Settings/AlarmSourceSettingsBody.razor:61` | `(_busy \|\| !view.MapAvailable)` | the option is unavailable — the reason is shown in words (D41-S4) |
| `Shared/Settings/BookingSettingsBody.razor:70` | `(!_isPro)` | no right — the plan |
| `Shared/Settings/IcalFeedRows.razor:26` | `(_isBusy \|\| _status is null)` | the action is already done or pending |
| `Shared/Settings/IntegrationsSettingsBody.razor:75` | `(_busyKey is not null)` | «виконується» — an action in progress (D41-S5) |
| `Shared/Settings/IntegrationsSettingsBody.razor:214` | `(_busyKey is not null)` | «виконується» — an action in progress (D41-S5) |
| `Shared/Settings/IntegrationsSettingsBody.razor:221` | `(_busyKey is not null)` | «виконується» — an action in progress (D41-S5) |
| `Shared/Settings/NotificationsSettingsBody.razor:71` | `_pushSaving.Contains(row.Id)` | «виконується» — an action in progress (D41-S5) |
| `Shared/Settings/NotificationsSettingsBody.razor:141` | `_messengerBusy` | «виконується» — an action in progress (D41-S5) |
| `Shared/Settings/NotificationsSettingsBody.razor:145` | `_messengerBusy` | «виконується» — an action in progress (D41-S5) |
| `Shared/Settings/NotificationsSettingsBody.razor:153` | `_messengerBusy` | «виконується» — an action in progress (D41-S5) |
| `Shared/Settings/NotificationsSettingsBody.razor:167` | `_messengerBusy` | «виконується» — an action in progress (D41-S5) |
| `Shared/Settings/NotificationsSettingsBody.razor:402` | `(_saving.Contains(type.Key) \|\| (!typeOn && !ChannelsOf(type).Any(IsChannelConnected)))` | a state of the control, not the validity of a form |
| `Shared/Settings/NotificationsSettingsBody.razor:416` | `_saving.Contains(type.Key)` | a state of the control, not the validity of a form |
| `Shared/Settings/NotificationsSettingsBody.razor:431` | `(_saving.Contains(type.Key) \|\| !IsChannelConnected(ch))` | a state of the control, not the validity of a form |
| `Shared/Settings/NotificationsSettingsBody.razor:440` | `(_saving.Contains(type.Key) \|\| (!anyOn && !ChannelsOf(type).Any(IsChannelConnected)))` | a state of the control, not the validity of a form |
| `Shared/Settings/PaymentsCashAndRefundGroup.razor:53` | `(_cashAccepted ? null :` | a state of the control, not the validity of a form |
| `Shared/Settings/PaymentsCashAndRefundGroup.razor:53` | `(_cashAccepted ? null :` | a state of the control, not the validity of a form |
| `Shared/Settings/PeopleSettingsBody.razor:106` | `_busy.Contains(row.Key)` | «виконується» — an action in progress (D41-S5) |
| `Shared/Settings/PersonalInfoSettingsBody.razor:105` | `_avatarBusy` | «виконується» — an action in progress (D41-S5) |
| `Shared/Settings/PlanComparisonBody.razor:213` | `(_pendingPeriod is not null)` | the action is already done or pending |
| `Shared/Settings/PrivacySettingsBody.razor:53` | `_exportBusy` | «виконується» — an action in progress (D41-S5) |
| `Shared/Settings/PrivacySettingsBody.razor:78` | `_exportBusy` | «виконується» — an action in progress (D41-S5) |
| `Shared/Settings/PrivacySettingsBody.razor:113` | `_deletionBusy` | «виконується» — an action in progress (D41-S5) |
| `Shared/Settings/PrivacySettingsBody.razor:137` | `_deletionBusy` | «виконується» — an action in progress (D41-S5) |
| `Shared/Settings/SecuritySettingsBody.razor:161` | `_disconnectTelegramBusy` | «виконується» — an action in progress (D41-S5) |
| `Shared/Settings/SpaceBookingSettingsBody.razor:43` | `(_loading \|\| Tenant is null)` | a state of the control, not the validity of a form |
| `Shared/Settings/StoredPaymentMethodsBody.razor:45` | `_busyId.HasValue` | «виконується» — an action in progress (D41-S5) |
| `Shared/Settings/StoredPaymentMethodsBody.razor:55` | `(_busyId == method.Id)` | «виконується» — an action in progress (D41-S5) |
| `Shared/Settings/StoredPaymentMethodsBody.razor:56` | `(_busyId == method.Id)` | «виконується» — an action in progress (D41-S5) |
| `Shared/Settings/StudioSettingsBody.razor:243` | `_logoBusy` | «виконується» — an action in progress (D41-S5) |
| `Shared/Settings/SubscriptionSettingsBody.razor:94` | `_cancelling` | «виконується» — an action in progress (D41-S5) |
| `Shared/Settings/SubscriptionSettingsBody.razor:97` | `_cancelling` | «виконується» — an action in progress (D41-S5) |
| `Shared/Settings/SubscriptionSettingsBody.razor:261` | `(_actingRequestId == request.Id.Value)` | «виконується» — an action in progress (D41-S5) |
| `Shared/Settings/SubscriptionSettingsBody.razor:270` | `(_actingRequestId == request.Id.Value)` | «виконується» — an action in progress (D41-S5) |
| `Shared/Settings/SubscriptionSettingsBody.razor:277` | `(_actingRequestId == request.Id.Value)` | «виконується» — an action in progress (D41-S5) |
| `Shared/Settings/TeacherDisciplinesBoard.razor:135` | `(!neutral \|\| _busy)` | «виконується» — an action in progress (D41-S5) |
| `Shared/Settings/TeacherPaymentRulesGroup.razor:26` | `(locked ?` | locked by a rule or a state of the record |
| `Shared/Settings/TeacherPaymentRulesGroup.razor:26` | `(locked ?` | locked by a rule or a state of the record |
| `Shared/Settings/TeacherPaymentRulesGroup.razor:45` | `(_busy \|\| CashLocked)` | locked by a rule or a state of the record |
| `Shared/Settings/TelegramSettingsBody.razor:147` | `IsRevoking(channel.Id)` | «виконується» — an action in progress (D41-S5) |
| `Shared/Settings/TelegramSettingsBody.razor:161` | `_isIssuingCode` | «виконується» — an action in progress (D41-S5) |
| `Shared/ShopIssueSheet.razor:53` | `(_busy \|\| _charge is not null)` | the action is already done or pending |
| `Shared/SpaceHallsView.razor:102` | `(_confirming is not null)` | the action is already done or pending |
| `Shared/SubstitutionHostSheet.razor:61` | `(busy ?` | «виконується» — an action in progress (D41-S5) |
| `Shared/WhoCameList.razor:71` | `(Busy \|\| (Locked && !editable) \|\| row.ActorId is null \|\| (row.Fulfilment == PartFulfilment.Not` | locked by a rule or a state of the record |
| `Shared/WhoCameList.razor:91` | `(Busy \|\| Locked)` | locked by a rule or a state of the record |

## Keep — in progress («виконується»)

Sites whose whole expression is a busy, saving, loading or mutating state. The count per file:

| File | Sites |
|---|---|
| `Pages/Admin/Content/CreateContentPage.razor` | 1 |
| `Pages/Admin/Content/EditContentPage.razor` | 7 |
| `Pages/Admin/Gamification/GamificationPage.razor` | 1 |
| `Pages/Admin/Memberships/EditMembershipPage.razor` | 1 |
| `Pages/Admin/Shop/CreateProductPage.razor` | 1 |
| `Pages/Embed/BookingWidgetPage.razor` | 2 |
| `Pages/Notifications/InboxConversation.razor` | 1 |
| `Pages/Notifications/TeamChatPane.razor` | 1 |
| `Pages/Platform/Audit/AuditLogPage.razor` | 6 |
| `Pages/Platform/Billing/SubscriptionActionSheet.razor` | 3 |
| `Pages/Platform/Billing/SubscriptionDetailPage.razor` | 6 |
| `Pages/Platform/Billing/SubscriptionsPage.razor` | 26 |
| `Pages/Platform/Billing/UnansweredCharge.razor` | 1 |
| `Pages/Platform/Feedback/SupportInboxPage.razor` | 2 |
| `Pages/Platform/Integrations/IntegrationsOperabilityPage.razor` | 1 |
| `Pages/Platform/Legal/LegalDocumentEditorPage.razor` | 5 |
| `Pages/Platform/Legal/LegalDocumentsPage.razor` | 1 |
| `Pages/Platform/Outbox/OutboxSubscriberSheet.razor` | 1 |
| `Pages/Platform/Practitioners/CatalogueHideSheet.razor` | 2 |
| `Pages/Platform/Practitioners/OwnDisciplineTakedownSheet.razor` | 1 |
| `Pages/Platform/Practitioners/PractitionersPage.razor` | 6 |
| `Pages/Platform/Privacy/PrivacyRequestsPage.razor` | 6 |
| `Pages/Platform/Roles/PlatformRolesPage.razor` | 6 |
| `Pages/Platform/Studios/StudioStatusSheet.razor` | 2 |
| `Pages/Platform/OperatorWriteSheet.razor` | 3 |
| `Pages/Platform/Studios/StudiosPage.razor` | 5 |
| `Pages/Platform/Users/AccountControlSheet.razor` | 2 |
| `Pages/Platform/Users/MergeAccountsSheet.razor` | 1 |
| `Pages/Platform/Users/ReleaseEmptyDuplicateSheet.razor` | 1 |
| `Pages/Platform/Users/TelegramBindingRevokeSheet.razor` | 1 |
| `Pages/Platform/Users/UsersPage.razor` | 3 |
| `Pages/Practitioner/ContentHub/CreatePlatformContentPage.razor` | 1 |
| `Pages/Practitioner/ContentHub/EditPlatformContentPage.razor` | 6 |
| `Pages/Practitioner/EnrolPlanSheet.razor` | 1 |
| `Pages/Practitioner/InviteClassSheet.razor` | 1 |
| `Pages/Practitioner/ProposeHostLeasePage.razor` | 2 |
| `Pages/Practitioner/StudentMoreSheet.razor` | 1 |
| `Pages/Practitioner/TeacherSellSheet.razor` | 2 |
| `Pages/Public/BookedCancelLink.razor` | 1 |
| `Pages/Public/BookingPage.razor` | 5 |
| `Pages/Public/DataDeletionPage.razor` | 3 |
| `Pages/Public/MembershipPurchasePage.razor` | 2 |
| `Pages/Public/VenuelessBookingPage.razor` | 2 |
| `Shared/BecomeTeacherSheet.razor` | 3 |
| `Shared/ClientDetail.razor` | 2 |
| `Shared/ContentBlockEditor.razor` | 18 |
| `Shared/CrmClientDetail.razor` | 2 |
| `Shared/EventDetail.razor` | 7 |
| `Shared/EventFollowerView.razor` | 1 |
| `Shared/EventOwnerView.razor` | 9 |
| `Shared/FlowButton.razor` | 1 |
| `Shared/FlowCheckbox.razor` | 1 |
| `Shared/FlowClientPicker.razor` | 2 |
| `Shared/FlowDateTimeField.razor` | 2 |
| `Shared/FlowEntityPicker.razor` | 1 |
| `Shared/FlowInput.razor` | 1 |
| `Shared/FlowLineField.razor` | 1 |
| `Shared/FlowPageBack.razor` | 1 |
| `Shared/FlowRadio.razor` | 1 |
| `Shared/FlowSwitch.razor` | 1 |
| `Shared/FlowTextarea.razor` | 1 |
| `Shared/FlowTimeField.razor` | 1 |
| `Shared/Gallery.razor` | 1 |
| `Shared/GalleryEditor.razor` | 2 |
| `Shared/LeaderAddStep.razor` | 1 |
| `Shared/LearningPathEditor.razor` | 11 |
| `Shared/LearningPlanFormSection.razor` | 3 |
| `Shared/LearningPlanStudents.razor` | 1 |
| `Shared/OgImagePicker.razor` | 2 |
| `Shared/OptionPicker.razor` | 6 |
| `Shared/PractitionerDetail.razor` | 1 |
| `Shared/Settings/AlarmSourceSettingsBody.razor` | 1 |
| `Shared/Settings/BookingSettingsBody.razor` | 1 |
| `Shared/Settings/BookingWidgetSettings.razor` | 6 |
| `Shared/Settings/GoogleCalendarSettingsBody.razor` | 2 |
| `Shared/Settings/IcalFeedRows.razor` | 2 |
| `Shared/Settings/LeaderInviteSheet.razor` | 1 |
| `Shared/Settings/LeaderRemoveSheet.razor` | 1 |
| `Shared/Settings/LeadersSeekBlock.razor` | 4 |
| `Shared/Settings/MessengerSettingsBody.razor` | 1 |
| `Shared/Settings/MyTeachersSettingsBody.razor` | 1 |
| `Shared/Settings/NotificationsSettingsBody.razor` | 6 |
| `Shared/Settings/PaymentsSettingsBody.razor` | 5 |
| `Shared/Settings/PeopleSettingsBody.razor` | 1 |
| `Shared/Settings/PrivacyCorrectionSheet.razor` | 1 |
| `Shared/Settings/PublicCalendarFeedSettingsBody.razor` | 3 |
| `Shared/Settings/PushDeviceRow.razor` | 1 |
| `Shared/Settings/TeachInstagramSheet.razor` | 1 |
| `Shared/Settings/TeachZoomSheet.razor` | 1 |
| `Shared/Settings/TeacherDisciplinesBoard.razor` | 1 |
| `Shared/Settings/TenantNotificationDefaultsBody.razor` | 6 |
| `Shared/SocialLinks.razor` | 3 |
| `Shared/SubstitutionHostSheet.razor` | 1 |
| `Shared/TeacherSaleDetail.razor` | 1 |
| `Shared/TrustReflectionSheet.razor` (in `FlowOS.Web.UI`) | 2 |
| `Shared/WhoCameList.razor` | 3 |
| `Shared/WriteToBookedStep.razor` | 2 |

## How this table is taken

`git grep -nE '[dD]isabled="@' -- 'src/Web/**/*.razor'`, each expression read: only a busy/saving/loading name → «in progress»; a bound, a countdown, a lock, a plan or a time → «state»; a required-input or validity check on a key that submits → «change». A `disabled` with no `@` (a literal) is not counted. When a layer changes a site it removes the row here, so the table ends empty under «Change».
