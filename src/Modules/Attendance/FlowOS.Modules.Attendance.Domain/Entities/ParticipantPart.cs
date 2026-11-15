// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Domain.Entities;

// Entity within ActOccurrence's consistency boundary. Represents one role-holder's signature.
public sealed class ParticipantPart
{
    public ParticipantPartId Id { get; private set; }
    public ActRole Role { get; private set; }
    // Null when the role was recorded as not fulfilled (no subject arrived).
    public TrustSubjectRef? Subject { get; private set; }
    public PartFulfilment Fulfilment { get; private set; }
    public CommitKind CommitKind { get; private set; }
    public TrustSubjectRef RecordedBy { get; private set; }

    /// <summary>
    /// #6398 — the membership that covers a WALK-IN, read once when the part is first laid and never
    /// re-resolved (the same read-once discipline <c>Booking.MembershipId</c> established, so the seal
    /// draws on whatever was true at admission, not at spend time). Null for a Booked part — that path's
    /// membership lives on <c>Booking.MembershipId</c> instead — and for a walk-in nothing covers.
    /// </summary>
    public Guid? MembershipId { get; private set; }

    // #3155 — WHY this part is NotFulfilled, null unless it is. The timeout path and the host's roster
    // no-show both left RecordedBy=default, so they could not be told apart; this records the difference,
    // because only a Timeout non-fulfilment may be raised back to Present by a post-seal self-attestation
    // (owner ruling — the host's word is final).
    public NonFulfilmentSource? NonFulfilmentSource { get; private set; }

    /// <summary>
    /// #3088 — WHEN the participant said this about themselves, null if they never did.
    ///
    /// <para>Deliberately NOT a <c>CommitKind</c>. That enum answers how a person came to be committed to
    /// the class (Booked · WalkIn · HostAnchor) and stays true whoever later confirms it: a student who
    /// booked a week ago and confirms their own presence is still Booked. Self-attestation is a different
    /// axis — who vouches for the presence, not how the commitment arose — so folding it into CommitKind
    /// would have destroyed a fact to record another.</para>
    ///
    /// <para>Stamped even when the host already marked the part Present, because that pair is the whole
    /// point (see <see cref="Evidence"/>).</para>
    /// </summary>
    public DateTimeOffset? SelfAttestedAt { get; private set; }

    /// <summary>
    /// DEC-148 rule 2 — WHEN an order minted for exactly this walk-in was settled by a provider (online or
    /// POS), null if it never was. Never the desk/cash marker: that is the conductor's word, and the
    /// conductor is the one whose word a walk-in's dormancy distrusts.
    ///
    /// <para>Deliberately NOT a <see cref="PresenceEvidence"/> value, and it does not feed
    /// <see cref="Evidence"/>: paying is evidence of intent to be there, not of being there. It wakes a
    /// dormant walk-in only together with the conductor's Present mark standing at the seal
    /// (<c>ActOccurrence.IsUncorroboratedHostMarkedWalkIn</c>). One-way: a later refund does not clear it.</para>
    /// </summary>
    public DateTimeOffset? OwnPaymentSettledAt { get; private set; }

    /// <summary>
    /// DEC-148 rule 2 — WHEN the conductor first asked this walk-in to pay (a checkout for exactly this part may
    /// exist from then on), null if never. Decides removability only; it wakes nothing.
    /// </summary>
    public DateTimeOffset? OwnPaymentRequestedAt { get; private set; }

    /// <summary>
    /// #3088 — derived, never stored: who stands behind this part. See <see cref="PresenceEvidence"/>.
    /// A Pending part has said nothing yet, so it is <see cref="PresenceEvidence.None"/> regardless of
    /// self-attestation — a person cannot corroborate a fact nobody has asserted.
    /// </summary>
    public PresenceEvidence Evidence => Fulfilment switch
    {
        PartFulfilment.Pending => PresenceEvidence.None,
        _ => (RecordedBy != default, SelfAttestedAt.HasValue) switch
        {
            (true, true) => PresenceEvidence.Corroborated,
            (true, false) => PresenceEvidence.HostMarked,
            (false, true) => PresenceEvidence.SelfAttested,
            _ => PresenceEvidence.None,
        }
    };

    // Required by EF Core.
    private ParticipantPart() { }

    internal static ParticipantPart Create(
        ParticipantPartId id,
        ActRole role,
        TrustSubjectRef subject,
        CommitKind commitKind,
        TrustSubjectRef recordedBy,
        Guid? membershipId = null)
        => new()
        {
            Id = id,
            Role = role,
            Subject = subject,
            Fulfilment = PartFulfilment.Present,
            CommitKind = commitKind,
            RecordedBy = recordedBy,
            MembershipId = membershipId,
        };

    // Only the host records a fresh not-fulfilled part (a roster no-show for someone with no pending
    // part), so #3155's provenance is Host — the host's word, never self-overturnable.
    internal static ParticipantPart CreateNotFulfilled(
        ParticipantPartId id,
        ActRole role,
        TrustSubjectRef? subject)
        => new()
        {
            Id = id,
            Role = role,
            Subject = subject,
            Fulfilment = PartFulfilment.NotFulfilled,
            CommitKind = CommitKind.Booked,
            RecordedBy = default,
            NonFulfilmentSource = ValueObjects.NonFulfilmentSource.Host,
        };

    // DEC-059 — a role expected but not yet checked in (roster pre-population, #2278).
    //
    // #3088 — this comment used to end "Nothing in the current Open()/check-in flow creates one yet". That
    // has been false since #2278: OpenActOccurrenceCommand passes ExpectedTeacher/ExpectedStudents and
    // ActOccurrence.ExpectPart calls this for each. Pending parts are the NORMAL state of a freshly opened
    // occurrence, not a hypothetical — which is precisely why self-attestation has something to resolve,
    // and why an unresolved one silently blocks Seal() and every trust edge behind it.
    // commitKind defaults to Booked — the kind every expected student/teacher part carries (#2278). The
    // auto-opened Host part (#3142) passes HostAnchor so a Pending host still reads as the host anchor,
    // exactly as the manually-opened Present host does; only its fulfilment differs (Pending, because the
    // clock opened the class and holds no proof the host was there).
    internal static ParticipantPart CreatePending(
        ParticipantPartId id,
        ActRole role,
        TrustSubjectRef? subject,
        CommitKind commitKind = CommitKind.Booked)
        => new()
        {
            Id = id,
            Role = role,
            Subject = subject,
            Fulfilment = PartFulfilment.Pending,
            CommitKind = commitKind,
            RecordedBy = default,
        };

    // Converts THIS part in place (never adds a duplicate part for the role). #3155 — the caller says WHY
    // (Timeout vs Host), because that decides whether a later self-attestation may raise it back.
    internal void MarkNotFulfilled(NonFulfilmentSource source)
    {
        Fulfilment = PartFulfilment.NotFulfilled;
        NonFulfilmentSource = source;
    }

    // #2278 — roster confirm: converts a Pending placeholder to Present in place (never adds a
    // duplicate part for the same role/subject). Subject is re-set because a substitute may check in
    // against a role expected for someone else (e.g. a sub teacher).
    internal void MarkPresent(TrustSubjectRef subject, CommitKind commitKind, TrustSubjectRef recordedBy)
    {
        Subject = subject;
        Fulfilment = PartFulfilment.Present;
        CommitKind = commitKind;
        RecordedBy = recordedBy;
        NonFulfilmentSource = null;
    }

    // DEC-255 D21-K9 (#7428) — the part passes to the person who actually leads. The previous holder's own word about themselves
    // (self-attestation, a reason for not being there) does not travel with it. A Present part stays Present on the host's word; any
    // other state is the new leader's to resolve.
    internal void MoveTo(TrustSubjectRef newSubject, TrustSubjectRef movedBy)
    {
        var wasPresent = Fulfilment == PartFulfilment.Present;
        Subject = newSubject;
        SelfAttestedAt = null;
        NonFulfilmentSource = null;
        Fulfilment = wasPresent ? PartFulfilment.Present : PartFulfilment.Pending;
        RecordedBy = wasPresent ? movedBy : default;
    }

    // #3088 — the participant's own word about their own body.
    //
    // `RecordedBy` is NOT touched. It names who laid the part, and overwriting it with the subject would
    // erase the fact that a host had already marked them — collapsing the corroborated state back into
    // self-attested-only, which is the exact distinction this change exists to create.
    internal void SelfAttestPresent(DateTimeOffset now)
    {
        Fulfilment = PartFulfilment.Present;
        SelfAttestedAt = now;
        NonFulfilmentSource = null;
    }

    // A person must be able to say «I was not there». Without it the only honest answer available to
    // someone who did not attend is silence — and silence is what leaves the part Pending, blocks the
    // seal, and takes the whole occurrence's trust chain down with it.
    internal void SelfAttestAbsent(DateTimeOffset now)
    {
        Fulfilment = PartFulfilment.NotFulfilled;
        SelfAttestedAt = now;
        NonFulfilmentSource = ValueObjects.NonFulfilmentSource.SelfDeclared;
    }

    // #6092, DEC-137 §4/§6 — account-merge re-point: Subject and RecordedBy are independent axes (one
    // names who this part is ABOUT, the other who LAID it), and either may equal the retired identity
    // on the same part, so ActOccurrence.ReassignParticipantSubject calls whichever applies. Neither
    // touches Fulfilment/Evidence/CommitKind — the merge changes WHO, never WHAT was recorded.
    internal void ReassignSubjectOnMerge(TrustSubjectRef newSubject) => Subject = newSubject;

    internal void ReassignRecordedByOnMerge(TrustSubjectRef newRecordedBy) => RecordedBy = newRecordedBy;

    // DEC-148 rule 2 — the first settlement wins: a second payment on the same order, or a redelivered
    // event, must not move the instant the walk-in's own money first landed.
    internal void RecordOwnPaymentSettled(DateTimeOffset settledAt) => OwnPaymentSettledAt ??= settledAt;

    internal void RecordOwnPaymentRequested(DateTimeOffset requestedAt) => OwnPaymentRequestedAt ??= requestedAt;

    // Host arbitration (#3088). Records the host as the recorder — they are now the one asserting it —
    // while LEAVING SelfAttestedAt intact: the participant did say something, and a host disagreeing with
    // them does not unsay it. Preserving both is what lets ActOccurrence detect the contradiction and
    // raise PresenceDisputed instead of overwriting a person's own word in silence.
    internal void HostResolve(PartFulfilment resolution, TrustSubjectRef host)
    {
        Fulfilment = resolution;
        RecordedBy = host;
        // #3155 — a host-resolved non-fulfilment is the host's word; mark it Host so self-attestation can
        // never overturn it. Resolving TO present clears any prior reason.
        NonFulfilmentSource = resolution == PartFulfilment.NotFulfilled ? ValueObjects.NonFulfilmentSource.Host : null;
    }
}
