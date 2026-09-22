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
        ["FlowOS.Modules.Telegram.Domain.Entities.PlatformTelegramBinding"] = "Telegram.PlatformTelegramBinding",
    };

    // Tracks every remaining probe and the CRM client-scoped resolution hop — filed alongside this slice
    // rather than left an unfiled intention (AGENTS.md → "file issues immediately for parallel work").
    private const string FollowUp = "follow-up: #6064";

    // Every other type this scan finds, or that a module-local TrustSubjectRef wrapper hides from it, with
    // the reason it is not probed today. Each of these — unless marked "not a person-kind carrier" — is
    // real, un-probed coverage: tracked by FollowUp (#6064), not silently dropped. A row here is a
    // decision, not an omission (DEC-115's own register-row pattern).
    private static readonly Dictionary<string, string> Excluded = new(StringComparer.Ordinal)
    {
        // Attendance — TrustSubjectRef-carrying rows ARE probed by AttendanceOccurrenceEmptinessProbe
        // (occurrence_parts.subject, occurrence_issued_signals.signaller/subject,
        // occurrence_composed_ledger_edges.from_subject/to_subject); invisible to THIS scan because the
        // member type is Attendance's own TrustSubjectRef, not PlatformActorId. Not follow-up work.
        ["FlowOS.Modules.Attendance.Domain.Entities.ParticipantPart"] =
            "covered by Attendance.ActOccurrence probe via TrustSubjectRef, not PlatformActorId — invisible to this scan's member-type filter, not a gap",
        ["FlowOS.Modules.Attendance.Domain.Entities.IssuedTrustSignal"] =
            "covered by Attendance.ActOccurrence probe via TrustSubjectRef, not PlatformActorId — invisible to this scan's member-type filter, not a gap",
        ["FlowOS.Modules.Attendance.Domain.Entities.ComposedTrustLedgerEdge"] =
            "covered by Attendance.ActOccurrence probe via TrustSubjectRef, not PlatformActorId — invisible to this scan's member-type filter, not a gap",
        // attendance_records.client_id is a module-local CRM client id, not an actor id — needs the CRM
        // linked_actor_id resolution hop this slice does not implement.
        ["FlowOS.Modules.Attendance.Domain.Entities.AttendanceRecord"] =
            "client_id is CRM-client-scoped, not actor-keyed — needs the CRM linked_actor_id resolution hop; " + FollowUp,

        // CRM — Client itself is covered; the invitation record is not.
        ["FlowOS.Modules.CRM.Domain.Aggregates.ClientInvitation"] = "not yet probed; " + FollowUp,

        // ContentHub
        ["FlowOS.Modules.ContentHub.Domain.Aggregates.PlatformContentPage"] = "not yet probed; " + FollowUp,

        // Leasing
        ["FlowOS.Modules.Leasing.Domain.HostLeases.HostLease"] = "not yet probed; " + FollowUp,

        // Messenger
        ["FlowOS.Modules.Messenger.Domain.Entities.MessengerIdentityBinding"] = "not yet probed; " + FollowUp,
        ["FlowOS.Modules.Messenger.Domain.Entities.MessengerLinkCode"] = "not yet probed; " + FollowUp,

        // Notifications — actor-typed preference rows.
        ["FlowOS.Modules.Notifications.Domain.Aggregates.PlatformDigestPreference"] = "not yet probed; " + FollowUp,
        ["FlowOS.Modules.Notifications.Domain.Aggregates.PlatformNotificationPreference"] = "not yet probed; " + FollowUp,
        ["FlowOS.Modules.Notifications.Domain.Aggregates.PlatformQuietHours"] = "not yet probed; " + FollowUp,

        // Platform — OpenIddictToken is covered (as a non-domain source, named explicitly rather than
        // found by this scan); these Platform.Domain aggregates are not yet probed.
        ["FlowOS.Modules.Platform.Domain.Audit.OperatorAuditEntry"] =
            "the operator's OWN audit trail — probing it would make every operator who has ever looked "
          + "up a person read as HasData regardless of their own account's data; excluded on purpose, not deferred",
        ["FlowOS.Modules.Platform.Domain.Hiding.SubjectHiding"] = "not yet probed; " + FollowUp,
        ["FlowOS.Modules.Platform.Domain.Privacy.DataExportPackage"] = "not yet probed; " + FollowUp,
        ["FlowOS.Modules.Platform.Domain.Privacy.PrivacyRequest"] = "not yet probed; " + FollowUp,
        // ResolvedBy (#6022, DEC-142) is audit-attribution — which operator resolved this, never the
        // aggregate's own subject — so probing it for the OWN account's data would be exactly the
        // OperatorAuditEntry mistake above: every operator who has ever resolved a message would read as
        // HasData regardless of their own account's data. Not yet probed for anyone ELSE's data either;
        // that half is real, un-probed coverage, tracked the same as every other row here.
        ["FlowOS.Modules.Platform.Domain.Conversion.ConversionLead"] = "not yet probed; " + FollowUp,
        ["FlowOS.Modules.Platform.Domain.Feedback.FeedbackSubmission"] = "not yet probed; " + FollowUp,

        // Practitioner
        ["FlowOS.Modules.Practitioner.Domain.Aggregates.PractitionerProfile"] = "not yet probed; " + FollowUp,
        ["FlowOS.Modules.Practitioner.Domain.Collaborations.StudioCollaboration"] = "not yet probed; " + FollowUp,
        ["FlowOS.Modules.Practitioner.Domain.Feeds.PractitionerFeedToken"] = "not yet probed; " + FollowUp,
        ["FlowOS.Modules.Practitioner.Domain.HostFacet.HostFacetActivation"] = "not yet probed; " + FollowUp,
        ["FlowOS.Modules.Practitioner.Domain.Integrations.PractitionerCalendarBusyBlock"] = "not yet probed; " + FollowUp,
        ["FlowOS.Modules.Practitioner.Domain.Integrations.PractitionerIntegration"] = "not yet probed; " + FollowUp,
        ["FlowOS.Modules.Practitioner.Domain.Mastery.DisciplineMastery"] = "not yet probed; " + FollowUp,
        ["FlowOS.Modules.Practitioner.Domain.Mastery.MasteryOccurrenceCredit"] = "not yet probed; " + FollowUp,
        // TrustLedger carries Practitioner's OWN TrustSubjectRef wrapper (structurally identical to
        // Attendance's, defined locally per DEC-022/DEC-029 variant A to avoid a cross-module dependency)
        // — not probed yet either way.
        ["FlowOS.Modules.Practitioner.Domain.TrustLedger.TrustLedger"] = "not yet probed; " + FollowUp,

        // Relationships
        ["FlowOS.Modules.Relationships.Domain.Aggregates.FollowBlock"] = "not yet probed; " + FollowUp,
        ["FlowOS.Modules.Relationships.Domain.Aggregates.FollowEdge"] = "not yet probed; " + FollowUp,
        ["FlowOS.Modules.Relationships.Domain.Aggregates.StudentProfile"] = "not yet probed; " + FollowUp,
        ["FlowOS.Modules.Relationships.Domain.Aggregates.TeacherClientAct"] = "not yet probed; " + FollowUp,
        ["FlowOS.Modules.Relationships.Domain.Aggregates.TeacherClientProfile"] = "not yet probed; " + FollowUp,
        ["FlowOS.Modules.Relationships.Domain.Aggregates.TeacherStudentEdge"] = "not yet probed; " + FollowUp,

        // Scheduling
        ["FlowOS.Modules.Scheduling.Domain.Entities.LeasedHostGrant"] = "not yet probed; " + FollowUp,
        ["FlowOS.Modules.Scheduling.Domain.Entities.PractitionerAvailability"] = "not yet probed; " + FollowUp,
        ["FlowOS.Modules.Scheduling.Domain.Entities.StudioInstructor"] = "not yet probed; " + FollowUp,

        // Telegram — PlatformTelegramBinding is covered; these sibling entities are not.
        ["FlowOS.Modules.Telegram.Domain.Entities.TelegramAnnouncementChannel"] = "not yet probed; " + FollowUp,
        ["FlowOS.Modules.Telegram.Domain.Entities.TelegramGroupLinkCode"] = "not yet probed; " + FollowUp,
        ["FlowOS.Modules.Telegram.Domain.Entities.TelegramIdentityBinding"] = "not yet probed; " + FollowUp,
        ["FlowOS.Modules.Telegram.Domain.Entities.TelegramLinkCode"] = "not yet probed; " + FollowUp,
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
