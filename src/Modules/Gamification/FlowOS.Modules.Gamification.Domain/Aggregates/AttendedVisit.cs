// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Gamification.Domain.ValueObjects;

namespace FlowOS.Modules.Gamification.Domain.Aggregates;

/// <summary>
/// One class a subject attended, as Gamification knows it (#7398, DEC-248 item 8): the fact the counting triggers count — «N
/// attendances» now, «a streak of N weeks» with #7335. It is Gamification's own state built from Attendance's events
/// (<c>docs/domain/gamification.md</c>: policies evaluate events through their own state), so a count «with this owner, since this rule
/// was created» is one read here instead of a join of Attendance and Scheduling on every class.
/// </summary>
/// <remarks>
/// <para>The owner is the owner of the CLASS (the slot's owner), recorded when the visit is: a studio's class is counted for the studio's
/// rules and a teacher's for the teacher's, whichever hall it was held in. The tenant follows the owner (present iff a studio) and the
/// subject must pair with it — a studio's CRM client, or a teacher's platform actor — the same pairing every award makes.</para>
/// <para>Presence only (D20-R7, RES-007): a visit says the person was there, never what anyone thought of the class.</para>
/// <para>A presence corrected away after the seal voids the visit rather than deleting it, and a later correction back reinstates it; a
/// void counts for nothing from then on, and what a rule already gave is never taken back (DEC-369 item 3).</para>
/// </remarks>
public sealed class AttendedVisit : INullableTenantOwned
{
    public AttendedVisitId Id { get; private set; }
    public TenantId? TenantId { get; private set; }
    public RewardOwnerKind OwnerKind { get; private set; }
    public Guid OwnerId { get; private set; }
    public RewardOwner Owner => new(OwnerKind, OwnerId);
    public GamificationSubjectKind SubjectKind { get; private set; }
    public Guid SubjectId { get; private set; }
    public GamificationSubject Subject => new(SubjectKind, SubjectId);
    public Guid OccurrenceId { get; private set; }

    /// <summary>When the class was held (its scheduled start) — what «since the rule was created» and a week of a streak are measured by.</summary>
    public DateTimeOffset AttendedAt { get; private set; }

    public string Source { get; private set; } = string.Empty;
    public DateTimeOffset RecordedAt { get; private set; }
    public DateTimeOffset? VoidedAt { get; private set; }
    public bool IsVoided => VoidedAt is not null;

    // Required by EF Core for materialization.
    private AttendedVisit() { }

    public static AttendedVisit Record(
        RewardOwner owner, GamificationSubject subject, Guid occurrenceId, DateTimeOffset attendedAt, DateTimeOffset now)
    {
        if (owner.IsUnowned)
            throw new InvalidOperationException("gamification.visit_owner_required");
        if (occurrenceId == Guid.Empty)
            throw new InvalidOperationException("gamification.visit_occurrence_required");
        subject.EnsureTenantPairing(owner.TenantId);

        return new AttendedVisit
        {
            Id = AttendedVisitId.New(),
            TenantId = owner.TenantId,
            OwnerKind = owner.Kind,
            OwnerId = owner.Id,
            SubjectKind = subject.Kind,
            SubjectId = subject.Id,
            OccurrenceId = occurrenceId,
            AttendedAt = attendedAt,
            Source = SourceOf(occurrenceId, subject),
            RecordedAt = now,
        };
    }

    /// <summary>The visit's key and the trigger reference of what it unlocks: <c>occurrence:&lt;id&gt;:&lt;subject&gt;</c> (DEC-248 item 8),
    /// distinct by construction from a learning plan's <c>step:</c> and <c>completed:</c> keys, so one class never awards twice.</summary>
    public static string SourceOf(Guid occurrenceId, GamificationSubject subject) => $"occurrence:{occurrenceId}:{subject.Id}";

    public bool Void(DateTimeOffset now)
    {
        if (IsVoided)
            return false;

        VoidedAt = now;
        return true;
    }

    public bool Reinstate()
    {
        if (!IsVoided)
            return false;

        VoidedAt = null;
        return true;
    }

    // The class's owner changed after the visit was recorded (a hosting request confirmed, a class handed over): the visit counts for the
    // class's owner now. The subject must still pair with it, so a studio's client never becomes a teacher's visit.
    public bool MoveToOwner(RewardOwner owner)
    {
        if (owner == Owner)
            return false;
        if (owner.IsUnowned)
            throw new InvalidOperationException("gamification.visit_owner_required");
        Subject.EnsureTenantPairing(owner.TenantId);

        OwnerKind = owner.Kind;
        OwnerId = owner.Id;
        TenantId = owner.TenantId;
        return true;
    }

    // DEC-137 §4 — the same rule as Achievement.MoveSubjectOnMerge: only a PlatformActor subject is a person; a client sharing the Guid is not.
    public bool MoveSubjectOnMerge(PlatformActorId retired, PlatformActorId survivor)
    {
        if (SubjectKind != GamificationSubjectKind.PlatformActor || SubjectId != retired.Value)
            return false;

        SubjectId = survivor.Value;
        // The key names the subject, so it follows it: a lookup of the survivor's visit to this class must find this row.
        Source = SourceOf(OccurrenceId, Subject);
        return true;
    }

    // #7486 / DEC-277 item 5 — see Achievement.MoveClientOnMerge. The key names the subject, so it follows it, as in MoveSubjectOnMerge.
    public bool MoveClientOnMerge(Guid retiredClientId, Guid survivorClientId)
    {
        if (SubjectKind != GamificationSubjectKind.Client || SubjectId != retiredClientId)
            return false;

        SubjectId = survivorClientId;
        Source = SourceOf(OccurrenceId, Subject);
        return true;
    }

    // A teacher's own class stays theirs under the survivor; a studio owner sharing the Guid is not this person.
    public bool MoveOwnerOnMerge(PlatformActorId retired, PlatformActorId survivor)
    {
        if (OwnerKind != RewardOwnerKind.Practitioner || OwnerId != retired.Value)
            return false;

        OwnerId = survivor.Value;
        return true;
    }
}
