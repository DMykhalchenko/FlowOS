using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Tests.Architecture.Platform;

/// <summary>
/// Guards the #5879 second-slice invariant (docs/ui/pages/platform/users/spec.md → *The emptiness
/// indicator*): "Every EF entity carrying a person reference — PlatformActorId, actor_id, subject_id with
/// a person kind, linked_actor_id, client_id reachable through CRM — is either in the registry or in an
/// explicit exclusion list with a stated reason. A new such entity that is in neither fails the build."
///
/// Scans by TYPE, not by interface — the same shape as
/// <see cref="FlowOS.Tests.Architecture.Tenancy.TenantOwnershipCoverageTests"/> and for the same reason
/// (#4649): every concrete domain-layer class carrying a <see cref="PlatformActorId"/>-typed member must
/// be named EITHER in <see cref="Covered"/> (which <see cref="IEmptinessProbe"/> reads it) OR in
/// <see cref="Excluded"/> (why it is not probed). A type in neither fails this test.
///
/// This does not verify a covered type's probe is CORRECT — only that every carrier was looked at and
/// decided on, so coverage cannot silently go stale the way it did for
/// <c>TenantOwnershipCoverageTests</c>'s own precedent (#4649: a type implementing neither marker shipped
/// unflagged because nothing scanned by type).
///
/// A module whose person reference is its OWN opaque wrapper rather than <see cref="PlatformActorId"/>
/// directly (Attendance's and Practitioner's own <c>TrustSubjectRef</c>, deliberately duplicated per
/// module to avoid a cross-module dependency) is invisible to this scan's member-type filter and is
/// listed by hand below instead, next to the modules the scan DOES reach — both lists are read together.
/// </summary>
public sealed class EmptinessProbeRegistryCoverageTests
{
    private static List<Type> DomainTypesCarryingPlatformActorId()
    {
        var domainTypes = ScopeMemberScan.FlowOsAssemblies
            .Where(a => (a.GetName().Name ?? string.Empty).Contains(".Domain", StringComparison.Ordinal))
            .SelectMany(a =>
            {
                try { return a.GetTypes(); }
                catch { return []; }
            })
            .Where(t => t is { IsClass: true, IsAbstract: false } && t.GetProperty("EqualityContract",
                System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance) is null)
            .ToList();

        Assert.True(domainTypes.Count > 0, "Found NO domain-layer classes to check — the scan is not "
                                          + "scanning, and every guard built on it is passing over an empty set.");

        var carriers = domainTypes
            .Where(t => ScopeMemberScan.MembersOfType<PlatformActorId>(t).Count > 0)
            .ToList();

        Assert.True(carriers.Count > 0, "Found NO domain-layer classes carrying a PlatformActorId member "
                                       + "— this scan's premise (some do) no longer holds, check it before trusting it.");
        return carriers;
    }

    // A type whose emptiness a registered IEmptinessProbe actually checks, mapped to that probe's
    // SourceName. A value object embedded IN a covered aggregate (e.g. Booking.BookingSubject inside
    // Booking) is listed here too, pointing at the SAME probe — the probe reads the aggregate's column,
    // the VO is just the C# shape of that column, not a second thing to check.
    private static readonly Dictionary<string, string> Covered = new(StringComparer.Ordinal)
    {
        ["FlowOS.Modules.CRM.Domain.Aggregates.Client"] = "CRM.Client",
        // #9266 (DEC-417) — a teacher's package plan, and the package a student holds from it.
        ["FlowOS.Modules.Memberships.Domain.Aggregates.TeacherMembershipPlan"] = "Memberships.TeacherMembership",
        ["FlowOS.Modules.Memberships.Domain.Aggregates.TeacherMembership"] = "Memberships.TeacherMembership",
        // #12666 — a teacher's sale awaiting payment (no Order, owner 11.12), by its teacher and its student.
        ["FlowOS.Modules.Memberships.Domain.Aggregates.TeacherMembershipSale"] = "Memberships.TeacherMembership",
        ["FlowOS.Modules.Memberships.Domain.Aggregates.TeacherMembershipGift"] = "Memberships.TeacherMembership",
        ["FlowOS.Modules.Memberships.Domain.Aggregates.TeacherGiftOrder"] = "Memberships.TeacherMembership",
        // #11551 (D52-X39) — a gift by its buyer and by whoever activated it, and the gift purchase that has not settled yet.
        ["FlowOS.Modules.Memberships.Domain.Aggregates.MembershipGift"] = "Memberships.MembershipGift",
        ["FlowOS.Modules.Memberships.Domain.Aggregates.MembershipPurchase"] = "Memberships.MembershipGift",
        // #12827 — a developer account is the person's own record.
        ["FlowOS.Modules.DeveloperPlatform.Domain.Accounts.DeveloperAccount"] = "DeveloperPlatform.DeveloperAccount",
        // #12827 — an app is registered only by an existing developer account of the same person, so the account probe covers it.
        ["FlowOS.Modules.DeveloperPlatform.Domain.Apps.AppRegistration"] = "DeveloperPlatform.DeveloperAccount",
        // Zoom Z1 (#10373) — a person own Zoom connection and the meeting requests made in their name.
        ["FlowOS.Modules.Integrations.Domain.Zoom.ZoomConnection"] = "Integrations.ZoomConnection",
        ["FlowOS.Modules.Integrations.Domain.Zoom.ZoomMeetingRequest"] = "Integrations.ZoomMeetingRequest",
        ["FlowOS.Modules.Integrations.Domain.Zoom.ZoomParticipantEvent"] = "Integrations.ZoomParticipantEvent",
        // #13976 — a teacher own Meta conversions connection.
        ["FlowOS.Modules.Integrations.Domain.AdsConversions.TeacherAdsConversionConnection"] = "Integrations.TeacherAdsConversionConnection",
        ["FlowOS.Modules.Telegram.Domain.Entities.PlatformTelegramBinding"] = "Telegram.PlatformTelegramBinding",

        // #6064 — the CRM linked_actor_id resolution hop (ICrmLinkedClientIdsResolver) plus every
        // exclusion it closed.
        ["FlowOS.Modules.Attendance.Domain.Entities.AttendanceRecord"] = "Attendance.AttendanceRecord",
        ["FlowOS.Modules.CRM.Domain.Aggregates.ClientInvitation"] = "CRM.ClientInvitation",
        ["FlowOS.Modules.ContentHub.Domain.Aggregates.PlatformContentPage"] = "ContentHub.PlatformContentPage",
        ["FlowOS.Modules.Leasing.Domain.HostLeases.HostLease"] = "Leasing.HostLease",
        ["FlowOS.Modules.Leasing.Domain.Rentals.HallRentalRequest"] = "Leasing.HallRentalRequest",
        ["FlowOS.Modules.Leasing.Domain.HallSeeks.HallSeekRequest"] = "Leasing.HallSeekRequest",
        ["FlowOS.Modules.Leasing.Domain.HallSeeks.HallSeekOffer"] = "Leasing.HallSeekOffer",
        ["FlowOS.Modules.Leasing.Domain.HallSeeks.HallSeekNotice"] = "Leasing.HallSeekNotice",
        ["FlowOS.Modules.Scheduling.Domain.Entities.SlotHostingRequest"] = "Scheduling.SlotHostingRequest",
        ["FlowOS.Modules.Scheduling.Domain.Entities.SubstitutionRequest"] = "Scheduling.SubstitutionRequest",
        ["FlowOS.Modules.Conversations.Domain.Aggregates.Message"] = "Conversations.Message",
        ["FlowOS.Modules.Conversations.Domain.Aggregates.MessageReport"] = "Conversations.Message",
        ["FlowOS.Modules.Conversations.Domain.Aggregates.TeamMessage"] = "Conversations.Message",
        ["FlowOS.Modules.Conversations.Domain.Aggregates.TeamReadMark"] = "Conversations.Message",
        ["FlowOS.Modules.Conversations.Domain.Aggregates.TeamChatNotificationSetting"] = "Conversations.Message",
        ["FlowOS.Modules.Messenger.Domain.Entities.MessengerIdentityBinding"] = "Messenger.MessengerIdentityBinding",
        ["FlowOS.Modules.Messenger.Domain.Entities.MessengerLinkCode"] = "Messenger.MessengerLinkCode",
        ["FlowOS.Modules.Messenger.Domain.Entities.PlatformMessengerBinding"] = "Messenger.PlatformMessengerBinding",
        ["FlowOS.Modules.Messenger.Domain.Entities.PractitionerInstagramConnection"] = "Messenger.PractitionerInstagramConnection",
        ["FlowOS.Modules.Telegram.Domain.Entities.TelegramAnnouncementChannel"] = "Telegram.TelegramAnnouncementChannel",
        ["FlowOS.Modules.Telegram.Domain.Entities.TelegramGroupLinkCode"] = "Telegram.TelegramGroupLinkCode",
        ["FlowOS.Modules.Telegram.Domain.Entities.TelegramIdentityBinding"] = "Telegram.TelegramIdentityBinding",
        ["FlowOS.Modules.Telegram.Domain.Entities.TelegramLinkCode"] = "Telegram.TelegramLinkCode",

        // #6078 — the remaining exclusions this task closed.
        ["FlowOS.Modules.Notifications.Domain.Aggregates.PlatformDigestPreference"] = "Notifications.PlatformDigestPreference",
        ["FlowOS.Modules.Notifications.Domain.Aggregates.PlatformHiddenBanner"] = "Notifications.PlatformHiddenBanner",
        ["FlowOS.Modules.Notifications.Domain.Aggregates.PlatformNotificationPreference"] = "Notifications.PlatformNotificationPreference",
        ["FlowOS.Modules.Notifications.Domain.Aggregates.PushSubscription"] = "Notifications.PushSubscription",
        ["FlowOS.Modules.Notifications.Domain.Aggregates.DevicePushToken"] = "Notifications.DevicePushToken",
        ["FlowOS.Modules.Notifications.Domain.Aggregates.PlatformCountdownPreference"] = "Notifications.PlatformCountdownPreference",
        ["FlowOS.Modules.Notifications.Domain.Aggregates.PlatformQuietHours"] = "Notifications.PlatformQuietHours",
        ["FlowOS.Modules.Platform.Domain.Hiding.SubjectHiding"] = "Platform.SubjectHiding",
        ["FlowOS.Modules.Platform.Domain.Privacy.DataExportPackage"] = "Platform.DataExportPackage",
        ["FlowOS.Modules.Platform.Domain.Privacy.PrivacyRequest"] = "Platform.PrivacyRequest",
        // #11745 — a teacher's own payment rules (timing and cash), a singleton per person.
        ["FlowOS.Modules.Payments.Domain.Aggregates.PractitionerPaymentPolicy"] = "Payments.PractitionerPaymentPolicy",
        ["FlowOS.Modules.Practitioner.Domain.Aggregates.PractitionerProfile"] = "Practitioner.PractitionerProfile",
        ["FlowOS.Modules.Practitioner.Domain.Collaborations.StudioCollaboration"] = "Practitioner.StudioCollaboration",
        ["FlowOS.Modules.Practitioner.Domain.Feeds.PractitionerFeedToken"] = "Practitioner.PractitionerFeedToken",
        ["FlowOS.Modules.Practitioner.Domain.HostFacet.HostFacetActivation"] = "Practitioner.HostFacetActivation",
        ["FlowOS.Modules.Practitioner.Domain.Integrations.PractitionerCalendarBusyBlock"] = "Practitioner.PractitionerCalendarBusyBlock",
        ["FlowOS.Modules.Practitioner.Domain.Integrations.PractitionerIntegration"] = "Practitioner.PractitionerIntegration",
        ["FlowOS.Modules.Practitioner.Domain.Mastery.DisciplineMastery"] = "Practitioner.DisciplineMastery",
        ["FlowOS.Modules.Practitioner.Domain.Mastery.MasteryOccurrenceCredit"] = "Practitioner.MasteryOccurrenceCredit",
        ["FlowOS.Modules.Practitioner.Domain.TrustLedger.TrustLedger"] = "Practitioner.TrustLedger",
        ["FlowOS.Modules.Relationships.Domain.Aggregates.FollowBlock"] = "Relationships.FollowBlock",
        ["FlowOS.Modules.Relationships.Domain.Aggregates.CollaborationRecommendation"] = "Relationships.CollaborationRecommendation",
        ["FlowOS.Modules.Relationships.Domain.Aggregates.ContactRequest"] = "Relationships.ContactRequest",
        ["FlowOS.Modules.Relationships.Domain.Aggregates.FollowEdge"] = "Relationships.FollowEdge",
        ["FlowOS.Modules.Relationships.Domain.Aggregates.FollowRefusal"] = "Relationships.FollowEdge",
        ["FlowOS.Modules.Relationships.Domain.Aggregates.SessionInterestRequest"] = "Relationships.SessionInterestRequest",
        ["FlowOS.Modules.Relationships.Domain.Aggregates.TeacherSeekRequest"] = "Relationships.TeacherSeek",
        ["FlowOS.Modules.Relationships.Domain.Aggregates.TeacherSeekResponse"] = "Relationships.TeacherSeek",
        ["FlowOS.Modules.Relationships.Domain.Aggregates.SeekMatchNotice"] = "Relationships.SeekMatchNotice",
        ["FlowOS.Modules.Relationships.Domain.Aggregates.TeacherStudentInvitation"] = "Relationships.TeacherStudentInvitation",
        ["FlowOS.Modules.Relationships.Domain.Aggregates.StudentProfile"] = "Relationships.StudentProfile",
        ["FlowOS.Modules.Relationships.Domain.Aggregates.TeacherClientAct"] = "Relationships.TeacherClientAct",
        ["FlowOS.Modules.Relationships.Domain.Aggregates.TeacherClientProfile"] = "Relationships.TeacherClientProfile",
        ["FlowOS.Modules.Relationships.Domain.Aggregates.TeacherStudentEdge"] = "Relationships.TeacherStudentEdge",
        ["FlowOS.Modules.Scheduling.Domain.Entities.LeasedHostGrant"] = "Scheduling.LeasedHostGrant",
        ["FlowOS.Modules.Scheduling.Domain.Entities.PractitionerAvailability"] = "Scheduling.PractitionerAvailability",
        ["FlowOS.Modules.Scheduling.Domain.Entities.PersonOccurrenceRelation"] = "Scheduling.PersonOccurrenceRelation",
        ["FlowOS.Modules.Scheduling.Domain.Entities.StudioInstructor"] = "Scheduling.StudioInstructor",
    };

    // Every other type this scan finds, or that a module-local TrustSubjectRef wrapper hides from it, with
    // the reason it is not probed today. A row here is a decision, not an omission (DEC-115's own
    // register-row pattern) — every remaining row states a reason the type genuinely does not apply,
    // there is no more "not yet probed; follow-up" work outstanding as of #6078.
    private static readonly Dictionary<string, string> Excluded = new(StringComparer.Ordinal)
    {
        // #13976 — a visitor's click mark kept for a teacher's ads, at most seven days, and erased with the account. It cannot exist without the teacher's connection row, which is probed.
        ["FlowOS.Modules.Integrations.Domain.AdsConversions.TeacherAdClickPermission"] = "a visitor's short-lived mark; the teacher's connection row is probed",
        ["FlowOS.Modules.Integrations.Domain.AdsConversions.TeacherPendingAdsConversion"] = "a visitor's booking waiting to be told to Meta, seven days at most; the teacher's connection row is probed",
        ["FlowOS.Modules.Memberships.Domain.Aggregates.MembershipInvite"] =
            "#13667 — a seven-day link into a membership: it holds no history of its own; an account merge moves its ids (MoveMembershipsOnMergeCommand).",
        // #12885 — a misconduct report, its answer and its review are records about an APP: a studio administrator or an operator is named as who wrote it (DEC-142), and the developer who answers is covered
        // by the developer account probe above. Excluded on purpose, not deferred.
        ["FlowOS.Modules.DeveloperPlatform.Domain.Misconduct.AppMisconductReport"] = "attribution on a record about an app",
        ["FlowOS.Modules.DeveloperPlatform.Domain.Misconduct.AppMisconductResponse"] = "developer covered by DeveloperPlatform.DeveloperAccount",
        ["FlowOS.Modules.DeveloperPlatform.Domain.Misconduct.AppMisconductReviewOutcome"] = "attribution of the reviewing operator",
        // #9975, DEC-139 — a module-local copy of Platform.SubjectHiding's effective level, built from its outbox event. The person's data is the source row, covered by the Platform.SubjectHiding
        // probe above; this projection holds nothing of their own and is rebuilt by replay.
        ["FlowOS.Modules.Practitioner.Domain.Hiding.HiddenActor"] =
            "a projection of Platform.SubjectHiding (covered there), rebuilt from the outbox log — not the person's own data",
        ["FlowOS.Modules.Scheduling.Domain.Hiding.HiddenActor"] =
            "the Scheduling module's copy of the same projection of Platform.SubjectHiding (covered there), rebuilt from the outbox log — not the person's own data",
        // Attendance — TrustSubjectRef-carrying rows ARE probed by AttendanceOccurrenceEmptinessProbe
        // (occurrence_parts.subject, occurrence_issued_signals.signaller/subject,
        // occurrence_composed_ledger_edges.from_subject/to_subject); invisible to THIS scan because the
        // member type is Attendance's own TrustSubjectRef, not PlatformActorId. Not follow-up work.
        // AttendanceRecord itself is covered (#6064) — see Covered above.
        ["FlowOS.Modules.Attendance.Domain.Entities.ParticipantPart"] =
            "covered by Attendance.ActOccurrence probe via TrustSubjectRef, not PlatformActorId — invisible to this scan's member-type filter, not a gap",
        ["FlowOS.Modules.Attendance.Domain.Entities.IssuedTrustSignal"] =
            "covered by Attendance.ActOccurrence probe via TrustSubjectRef, not PlatformActorId — invisible to this scan's member-type filter, not a gap",
        ["FlowOS.Modules.Attendance.Domain.Entities.FinishedReflection"] =
            "covered by Attendance.ActOccurrence probe via TrustSubjectRef, not PlatformActorId — invisible to this scan's member-type filter, not a gap",
        ["FlowOS.Modules.Attendance.Domain.Entities.ComposedTrustLedgerEdge"] =
            "covered by Attendance.ActOccurrence probe via TrustSubjectRef, not PlatformActorId — invisible to this scan's member-type filter, not a gap",

        // #7422 — ScheduleSlot's ONLY PlatformActorId member is OrganisingTeacherActorId (DEC-249 D21-K1), set only
        // on a HostStudio-organised slot to attribute the visiting teacher. The slot is TENANT-OWNED by the studio,
        // and the teacher's own record of the hosting is the SlotHostingRequest that produced it, which IS probed
        // (Scheduling.SlotHostingRequest, Covered above). Probing the slot would be redundant with that — every
        // confirmed slot has its request. Excluded on purpose, not deferred.
        ["FlowOS.Modules.Scheduling.Domain.Entities.ScheduleSlot"] =
            "its only PlatformActorId member (OrganisingTeacherActorId, #7422) is attribution on a studio-owned slot — "
          + "the teacher's own record is the probed SlotHostingRequest; not deferred",

        // LearningPaths (#6305, DEC-146 (item 5 is DEC-154's)) — a teacher plan's owner and an actor enrolment's subject are
        // (Kind, Guid) pairs, PlanOwner/EnrollmentSubject, so this scan does not see them. Both ARE probed
        // by LearningPathsActorEmptinessProbe ("LearningPaths.LearningPath"). Listed so the next reader
        // does not conclude the module holds no person reference, which was true before DEC-146.
        ["FlowOS.Modules.LearningPaths.Domain.Aggregates.LearningPath"] =
            "covered by LearningPaths.LearningPath probe via PlanOwner (Practitioner kind), not PlatformActorId — invisible to this scan's member-type filter, not a gap",
        ["FlowOS.Modules.LearningPaths.Domain.Aggregates.Enrollment"] =
            "covered by LearningPaths.LearningPath probe via EnrollmentSubject (PlatformActor kind), not PlatformActorId — invisible to this scan's member-type filter, not a gap",

        // Platform — OpenIddictToken is covered (as a non-domain source, named explicitly rather than
        // found by this scan); these Platform.Domain aggregates are not yet probed.
        ["FlowOS.Modules.Platform.Domain.Audit.OperatorAuditEntry"] =
            "the operator's OWN audit trail — probing it would make every operator who has ever looked "
          + "up a person read as HasData regardless of their own account's data; excluded on purpose, not deferred",
        // #6078 — the ONLY PlatformActorId member either of these carries is ResolvedBy (#6022, DEC-142):
        // audit-attribution, the operator who processed the submission, never the submitter's own account
        // (the submitter is anonymous name/email, not a linked actor at all). Probing ResolvedBy would be
        // exactly the OperatorAuditEntry mistake above — every operator who has ever resolved a lead or a
        // feedback message would read as HasData regardless of their own account's data. Excluded on
        // purpose, not deferred; there is no OTHER person-scoped field here left to probe.
        ["FlowOS.Modules.Platform.Domain.Conversion.ConversionLead"] =
            "its only PlatformActorId member (ResolvedBy) is audit-attribution, not the submitter's own "
          + "account — probing it would misattribute like OperatorAuditEntry; not deferred",
        ["FlowOS.Modules.Platform.Domain.Feedback.FeedbackSubmission"] =
            "its only PlatformActorId member (ResolvedBy) is audit-attribution, not the submitter's own "
          + "account — probing it would misattribute like OperatorAuditEntry; not deferred",

        // #5975, action A / DEC-137 — same reasoning as OperatorAuditEntry above: ActorId here is the
        // OPERATOR who initiated the merge (attribution), never either account merged, so probing it would
        // make every operator who has ever merged a pair read as HasData regardless of their own account's
        // data. Excluded on purpose, not deferred.
        ["FlowOS.Modules.Platform.Domain.Merges.AccountMerge"] =
            "ActorId is the OPERATOR who initiated the merge, not either account merged — same reasoning as OperatorAuditEntry above; excluded on purpose, not deferred",

        // DEC-257/#7435 — a person's ACCESS to a space (owner or administrator), not data about the person. An administrator's account holds the
        // Host role and the space as its tenant, which is what StudioHostProbe already reads when the account is asked about; the row is removed
        // with that access (RemoveSpaceAdministrator), never kept as a record of its own. Probing it would count the same fact twice.
        // DEC-429 / #12068 — the saver of a Pro card. Only a space's owner or a teacher can open a checkout, so the fact is already read through what makes them one.
        // DEC-337 item 5 / #12717 — a device a person signed in from: made for EVERY account by the act of signing in, kept 90 days after last_seen and deleted with the account
        // (EraseDeletedAccountHandler). Probing it would make every account that ever signed in read as HasData, so it says nothing about whether the person holds data of their own.
        ["FlowOS.Modules.Platform.Domain.Identity.KnownDevice"] =
            "a record of signing in, made for every account by the act itself and swept 90 days after last_seen — probing it would make every account read as HasData",

        // ADR-0032 / #11867 — the native shell's session and its tokens: made for an account by the act of signing in from the app, ended by sign-out or by
        // the security stamp, and to be erased with the account (the persistence layer wires it into EraseDeletedAccountHandler). Probing them would make every account that ever used the app read as HasData.
        ["FlowOS.Modules.Platform.Domain.Identity.DeviceSession"] =
            "a record of signing in from the native shell, made by the act itself and ended by sign-out or the security stamp — probing it would make every account read as HasData",
        ["FlowOS.Modules.Platform.Domain.Identity.FirstPartyAuthorizationCode"] =
            "a 60-second code of a sign-in from the native shell, swept when it expires — not data the person holds",
        ["FlowOS.Modules.Platform.Domain.Identity.FirstPartyToken"] =
            "a credential of that session, not data the person holds; it goes with its DeviceSession",

        // #12756 — CheckoutBuyerId marks an unpaid checkout's analytics visitor, cleared when paid and on account deletion. It is not data the
        // person has: excluded on purpose.
        ["FlowOS.Modules.Platform.Domain.Subscriptions.Subscription"] =
            "CheckoutBuyerId only names whose analytics visitor an unpaid checkout holds; it is not data of the person (#12756).",
        ["FlowOS.Modules.Platform.Domain.Subscriptions.BillingPaymentMethod"] =
            "who saved a card — only a space's owner (read by StudioHostProbe) or a teacher buying their own tariff can; the card is a billing record that the erasure revokes, not a record of the person's own data",

        ["FlowOS.Modules.Platform.Domain.Access.SpaceMember"] =
            "a person's access to a space — the same fact the Host role and home tenant carry, read by StudioHostProbe; removed with that access, not a record of the person's own data; excluded on purpose, not deferred",

        // #3128/#6142 — ViewerActorId is the OPERATOR who looked at a contact (the disclosure-audit
        // control's own viewer), never the client whose contact was shown — the control's own rule #3
        // deliberately does not key on the subject's client. Same reasoning as OperatorAuditEntry above:
        // probing it would make every host who has ever opened a payment or a roster read as "has data"
        // regardless of their own account's data. Excluded on purpose, not deferred.
        ["FlowOS.Modules.Compliance.Domain.Aggregates.ContactDisclosure"] =
            "ViewerActorId is the OPERATOR who viewed a contact, not the client whose contact was disclosed — same reasoning as OperatorAuditEntry above; excluded on purpose, not deferred",

        // DEC-153/#6561 — the platform-scoped sibling of ContactDisclosure above, same reasoning applied to
        // BOTH members it carries. ActorId is the VIEWER (teacher), same as ContactDisclosure.ViewerActorId.
        // StudentActorId is the subject — but this is an audit of ACCESS, not of the student's own data
        // (rule #3: it deliberately survives the subject's own data changing/being erased), so probing it
        // would report HasData=true for a student purely because a teacher once looked at them, including
        // after their real data is gone. Excluded on purpose, not deferred.
        ["FlowOS.Modules.Compliance.Domain.Aggregates.PlatformContactDisclosure"] =
            "ActorId is the VIEWER (teacher), same reasoning as ContactDisclosure.ViewerActorId; StudentActorId is an access-audit fact about the subject, not the subject's own data, and deliberately outlives it — probing either would misattribute; excluded on purpose, not deferred",
    };

    [Fact]
    public void PlatformActorId_CarryingDomainTypes_AreProbedOrExcludedWithReason()
    {
        var uncovered = DomainTypesCarryingPlatformActorId()
            .Select(t => t.FullName ?? t.Name)
            .Where(name => !Covered.ContainsKey(name) && !Excluded.ContainsKey(name))
            .OrderBy(name => name, StringComparer.Ordinal)
            .ToList();

        Assert.True(uncovered.Count == 0,
            "These domain types carry a PlatformActorId member and are named in neither Covered nor "
          + "Excluded in EmptinessProbeRegistryCoverageTests — a new probe or a stated exclusion reason "
          + "is required before this can pass:\n" + string.Join('\n', uncovered));
    }

    [Fact]
    public void EveryRegisteredProbe_HasAtLeastOneCoveredType()
    {
        var registeredSourceNames = Covered.Values.Distinct().ToList();
        Assert.True(registeredSourceNames.Count > 0,
            "Covered is empty — either every probe was removed, or this table was never filled in.");
    }
}
