// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Domain.ValueObjects;

namespace FlowOS.Modules.Attendance.Application.Queries;

/// <summary>One student who was Present when the occurrence sealed.</summary>
/// <param name="AttendanceId">
/// The participant part's own id. <c>Seal()</c> already mints exactly this value as an
/// <c>AttendanceId</c> when it republishes <c>AttendanceMarked</c>, and #3099's unique index on
/// <c>attendance_id</c> is what makes a redelivery idempotent — so the token is reused rather than
/// invented, and no schema changes.
/// </param>
/// <param name="MembershipId">
/// #6398 — the membership recorded directly on this part at admission, when it is a WALK-IN with no
/// confirmed booking. Null for a booked attendee (their membership travels via the booking instead, resolved
/// separately by the port) and for a walk-in nothing covers. The port draws on this only when no confirmed
/// booking claims the subject, so a real booking always wins and nobody is charged twice (#6398 review).
/// </param>
public readonly record struct SealedPresence(Guid AttendanceId, TrustSubjectRef Subject, Guid? MembershipId = null);

/// <summary>
/// #8656 — one draw that did not happen. <paramref name="ReasonCode"/> is the dot-namespaced domain error the draw threw
/// (<c>membership.expired</c>, ...) or <see cref="Unknown"/> when it threw anything else; the seal handlers record each on the
/// sealed occurrence so its seller is told, instead of the failure living in one log line. <paramref name="TeachersAbonement"/> (#14057) says
/// the abonement is the class owner's own, sold by a teacher, and not a studio's.
/// </summary>
public readonly record struct FailedVisitDraw(Guid AttendanceId, Guid MembershipId, string ReasonCode, DateTimeOffset FailedAt, bool TeachersAbonement = false)
{
    public const string Unknown = "attendance.visit_draw_failed";
}

/// <summary>
/// Draws a visit from the membership that admitted each person present, at the moment the occurrence
/// seals (#3120, owner ruling 2026-07-20: «визит списывается при закрытии»).
///
/// <para><b>Why a port, and why it is called by the seal HANDLERS rather than by the aggregate or by an
/// event.</b> Attendance may not reference Memberships or Booking, so the resolution lives in the
/// composition root (#1904) behind this contract. It is emphatically NOT hung on the
/// <c>OccurrenceSealed</c> domain event: #2544's outbox now DELIVERS that event (the interceptor drains
/// it in-transaction; <c>Ignore(DomainEvents)</c> is EF hygiene, not an opt-out — #3187), but no
/// <c>IOutboxEventHandler</c> CONSUMES it, so hanging consumption on it would still compile, pass its
/// tests, and silently never spend a visit. #3105 recorded that trap after it nearly happened during
/// #3096 — here it would cost real money instead of nothing.</para>
///
/// <para><b>Both seal paths must call this.</b> There are two — <c>SealActOccurrenceHandler</c> (the host
/// confirms) and <c>TimeoutSealActOccurrenceHandler</c> (the system, after the 24h grace window,
/// DEC-059 variant C). Wiring only the host path would be this issue's own defect repeated one turn
/// later: a rule implemented at one entry point of two, and #3067's <c>IsBookableAt</c> before it,
/// asked by three of seven.</para>
///
/// <para><b>Subjects are matched FORWARD, never reversed.</b> An implementation must not read
/// <see cref="TrustSubjectRef.Opaque"/> as a person id to look a booking up by — DEC-022 states outright
/// that the value must never be assumed to join to a person row, and a derived-id or erasure-sentinel
/// scheme stays deliberately open. Resolve bookings to actors and construct
/// <c>TrustSubjectRef.From(actor)</c> to compare, so the day opacity stops being an identity the match
/// simply finds nobody — and fails closed, spending nothing, rather than spending the wrong visit.</para>
/// </summary>
public interface ISealedVisitConsumptionPort
{
    /// <summary>
    /// <paramref name="classEndedAt"/> (#8656) is the occurrence's <c>ExpectedEndAt</c> — the day the class was held, which is the day each
    /// visit is drawn against. The seal day is not: the timeout sweep seals a class 25 hours after it ends.
    ///
    /// <para>Called AFTER the seal is durable. Consumption never precedes it: a class that failed to seal must
    /// charge nobody.</para>
    ///
    /// <para><b>Consumption is BEST-EFFORT-ONCE. Nothing retries it, and a failure needs a human.</b> An
    /// earlier version of this comment claimed the opposite — "a retry redraws" — which was false and is
    /// recorded here rather than quietly deleted, because a comment promising recovery is worse than no
    /// comment: it stops the next reader looking for the hole. Found by Tesseract reviewing #3125, and it
    /// is the same shape this issue exists to close — a stated guarantee with nothing behind it — except
    /// that here the cost is money rather than an empty table.</para>
    ///
    /// <para>Why no path redraws: the host path cannot repeat, because <c>Seal()</c> throws
    /// <c>act.occurrence_already_sealed</c> (<c>ActOccurrence.Seal()</c>) and the seal is durable before
    /// this is ever called — so pressing the button again fails BEFORE consumption. The timeout sweep
    /// cannot pick it up either, because <c>FindOpenPastGraceAsync</c> selects only OPEN occurrences and
    /// a sealed one never returns.</para>
    ///
    /// <para>So an implementation must make a partial failure LOUD and per-person, never abandon the
    /// remaining students, and never let a failure escape into the caller — the timeout sweep seals many
    /// occurrences in one pass, and one unpaid class must not stop the rest from being sealed at all.
    /// ADR-0015's outbox is now live (#2544), but consumption stays a DIRECT composed call rather than an
    /// event handler on purpose (the seal handlers must know a visit was spent synchronously); the
    /// remaining hardening is a retry, so until then this is a known manual-repair path and says so out loud.</para>
    /// </summary>
    ///
    /// <para>#8656 — returns the draws that FAILED, so the caller can make each visible to the studio. A visit already drawn
    /// (the unique-index duplicate) is not a failure and is not returned.</para>
    // #12666 — a null tenant is a class with no studio (DEC-364): no studio membership is drawn there, but the teacher's own
    // abonement is (DEC-417 item 4), and so is one at a teacher's class in a rented hall when no studio membership covered the visit.
    // Failures of a teacher draw are logged, never recorded on the occurrence: that record is the studio's (#8656).
    Task<IReadOnlyList<FailedVisitDraw>> ConsumeAsync(
        TenantId? tenantId,
        Guid slotId,
        DateTimeOffset classEndedAt,
        IReadOnlyList<SealedPresence> present,
        CancellationToken cancellationToken);
}
