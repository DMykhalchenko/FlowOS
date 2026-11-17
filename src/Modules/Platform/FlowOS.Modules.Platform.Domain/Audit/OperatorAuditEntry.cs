// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Platform.Domain.Audit;

// ADR-0022 §1 (#5971) — one row of the central, append-only operator audit trail: an operator changed
// something, or looked at a person or a studio. Owned by the operator (IPlatformOwned), never by a tenant:
// a platform actor has no tenant (DEC-011 (only its InstructorAssignment part is DEC-031's)).
//
// APPEND-ONLY BY SHAPE: every member has a private setter and the only ways to build one are the Record*
// factories, so application code has no path to change an entry. Rows leave only through the retention
// sweep, which is itself recorded (RecordRetentionSweep).
//
// SubjectStudioId is a plain Guid on purpose, not a TenantId: it REFERENCES the studio the subject belongs
// to but does not SCOPE the row to it. PlatformScopeInvariantTests matches the TenantId type under any
// property name and holds no exceptions, so typing it TenantId would make this entry a tenant-carrying
// platform-owned type — the exact thing DEC-011 forbids.
public sealed partial class OperatorAuditEntry : IPlatformOwned
{
    // ADR-0022 §1 leaves Actor nullable on a migrated legacy row, but IPlatformOwned.ActorId is not
    // nullable. Decided 2026-09-21 in the #5971 session: a well-known sentinel instead of a null, with the
    // original actor string kept in LegacyActor. Nothing can mint the sentinel by accident — a real
    // operator id is a random Guid.
    public static readonly PlatformActorId LegacyOperator = PlatformActorId.From(Guid.Empty);

    // The retention sweep is not an operator, but it writes to the trail it prunes and every entry has an
    // actor. A second sentinel, distinct from LegacyOperator so "unknown person" and "the system" never mix.
    public static readonly PlatformActorId SystemActor = PlatformActorId.From(Guid.Parse("00000000-0000-0000-0000-000000000001"));

    public const int MaxActionLength = 128;
    public const int MaxReasonLength = 1000;
    public const int MaxLegacyActorLength = 256;
    public const int MaxSearchTermLength = 64;
    public const int MaxCorrelationIdLength = 64;

    [GeneratedRegex(@"^[a-z][a-z0-9_]*(\.[a-z][a-z0-9_]*)+$", RegexOptions.CultureInvariant, matchTimeoutMilliseconds: 250)]
    private static partial Regex ActionKeyPattern();

    public Guid Id { get; private set; }
    public PlatformActorId ActorId { get; private set; }
    public string? LegacyActor { get; private set; }
    public string Action { get; private set; } = string.Empty;
    public OperatorAuditSubjectKind? SubjectKind { get; private set; }
    public Guid? SubjectId { get; private set; }
    public Guid? SubjectStudioId { get; private set; }
    public string? Reason { get; private set; }
    public string? SearchTerm { get; private set; }
    public string? CorrelationId { get; private set; }
    public Guid? SourceEventId { get; private set; }
    public DateTimeOffset OccurredAtUtc { get; private set; }

    private readonly List<OperatorAuditFieldChange> _changes = [];

    // DEC-306 — what the change turned into: «було → стало» per field. Empty for a read, a search and every entry written before this existed.
    public IReadOnlyList<OperatorAuditFieldChange> Changes => _changes;

    private OperatorAuditEntry() { }

    /// <summary>An operator changed something. <paramref name="reason"/> is mandatory (DEC-306, D34-F4): a changing
    /// entry with no reason is refused (<c>platform.audit_reason_required</c>), so no changing action reaches the trail
    /// without one whatever its own handler checks. A read and a search record no reason and never come through here.
    /// <paramref name="sourceEventId"/> is the outbox message an entry was written FROM (the cross-module
    /// bridge, where delivery is at-least-once); a unique index on it makes a redelivery a no-op. Null for
    /// an entry written directly in the change's own transaction.</summary>
    public static OperatorAuditEntry RecordChange(
        PlatformActorId actor,
        string action,
        OperatorAuditSubjectKind subjectKind,
        Guid subjectId,
        Guid? subjectStudioId,
        string reason,
        string? correlationId,
        DateTimeOffset now,
        Guid? sourceEventId = null,
        IReadOnlyList<OperatorAuditFieldChange>? changes = null)
    {
        if (string.IsNullOrWhiteSpace(reason))
            throw new InvalidOperationException("platform.audit_reason_required");

        var entry = Create(actor, action, subjectKind, subjectId, subjectStudioId, reason, searchTerm: null, correlationId, now);
        entry.SourceEventId = sourceEventId;
        foreach (var change in changes ?? [])
            entry._changes.Add(Normalise(change));
        return entry;
    }

    // A field the registry does not name is refused, not stored: the registry is what keeps a personal value out of the trail.
    private static OperatorAuditFieldChange Normalise(OperatorAuditFieldChange change)
    {
        if (!OperatorAuditFields.All.Contains(change.Field))
            throw new InvalidOperationException("platform.audit_field_unknown");

        return new OperatorAuditFieldChange(change.Field, Short(change.Before), Short(change.After));

        static string? Short(string? value) =>
            string.IsNullOrWhiteSpace(value) ? null : Truncate(value.Trim(), OperatorAuditFieldChange.MaxValueLength);
    }

    /// <summary>An operator opened a detail view that shows personal data — one entry per opening.</summary>
    public static OperatorAuditEntry RecordOpen(
        PlatformActorId actor,
        string action,
        OperatorAuditSubjectKind subjectKind,
        Guid? subjectId,
        Guid? subjectStudioId,
        string? correlationId,
        DateTimeOffset now)
        => Create(actor, action, subjectKind, subjectId, subjectStudioId, reason: null, searchTerm: null, correlationId, now);

    /// <summary>An operator searched for a person or a studio — one entry per search, not per row returned.
    /// The term is stored masked; the unmasked term never reaches this type's state.</summary>
    public static OperatorAuditEntry RecordSearch(
        PlatformActorId actor,
        string action,
        string searchTerm,
        string? correlationId,
        DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(searchTerm))
            throw new InvalidOperationException("platform.audit_search_term_required");

        return Create(actor, action, subjectKind: null, subjectId: null, subjectStudioId: null,
            reason: null, SearchTermMask.Mask(searchTerm), correlationId, now);
    }

    /// <summary>The retention sweep deleting expired entries — the trail's only delete path is recorded in it.</summary>
    public static OperatorAuditEntry RecordRetentionSweep(int deletedCount, DateTimeOffset cutoff, DateTimeOffset now)
        => Create(SystemActor, OperatorAuditActions.RetentionSweep, OperatorAuditSubjectKind.AuditLog,
            subjectId: null, subjectStudioId: null,
            reason: $"deleted {deletedCount} entries older than {cutoff:O}", searchTerm: null, correlationId: null, now);

    /// <summary>A studio's own settings changed by an actor the recording code holds only as a string — a
    /// Host, or the provisioning and seeding jobs ("seed", "provisioning"), none of which is an operator with a
    /// <see cref="PlatformActorId"/>. Written under <see cref="LegacyOperator"/> with the string kept in
    /// <c>LegacyActor</c>, exactly as an unresolvable migrated row is: the trail records the fact without
    /// inventing an operator identity for it.</summary>
    public static OperatorAuditEntry RecordStudioSettingsUpdate(
        string actor, Guid studioId, DateTimeOffset occurredAt)
    {
        var entry = Create(LegacyOperator, OperatorAuditActions.TenantsSettingsUpdate, OperatorAuditSubjectKind.Studio,
            studioId, studioId, reason: null, searchTerm: null, correlationId: null, occurredAt);
        entry.LegacyActor = Truncate(actor, MaxLegacyActorLength);
        return entry;
    }

    /// <summary>A row carried over from the retired AdminAuditLog. <paramref name="actor"/> is the resolved
    /// operator, or <see cref="LegacyOperator"/> with the original string in <paramref name="legacyActor"/>
    /// when it could not be resolved.</summary>
    public static OperatorAuditEntry RecordMigrated(
        PlatformActorId actor,
        string? legacyActor,
        string action,
        Guid studioId,
        string? reason,
        DateTimeOffset occurredAt)
    {
        var entry = Create(actor, action, OperatorAuditSubjectKind.Studio, studioId, studioId,
            reason, searchTerm: null, correlationId: null, occurredAt);
        entry.LegacyActor = legacyActor is null ? null : Truncate(legacyActor, MaxLegacyActorLength);
        return entry;
    }

    private static OperatorAuditEntry Create(
        PlatformActorId actor,
        string action,
        OperatorAuditSubjectKind? subjectKind,
        Guid? subjectId,
        Guid? subjectStudioId,
        string? reason,
        string? searchTerm,
        string? correlationId,
        DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(action) || action.Length > MaxActionLength || !ActionKeyPattern().IsMatch(action))
            throw new InvalidOperationException("platform.audit_action_invalid");

        if (subjectId is not null && subjectKind is null)
            throw new InvalidOperationException("platform.audit_subject_kind_required");

        return new OperatorAuditEntry
        {
            Id = Guid.NewGuid(),
            ActorId = actor,
            Action = action,
            SubjectKind = subjectKind,
            SubjectId = subjectId,
            SubjectStudioId = subjectStudioId,
            Reason = string.IsNullOrWhiteSpace(reason) ? null : Truncate(reason.Trim(), MaxReasonLength),
            SearchTerm = searchTerm,
            CorrelationId = string.IsNullOrWhiteSpace(correlationId) ? null : Truncate(correlationId, MaxCorrelationIdLength),
            OccurredAtUtc = now,
        };
    }

    private static string Truncate(string value, int max) => value.Length > max ? value[..max] : value;
}
