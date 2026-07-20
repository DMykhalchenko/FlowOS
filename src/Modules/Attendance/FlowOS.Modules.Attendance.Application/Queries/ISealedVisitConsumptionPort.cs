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
public readonly record struct SealedPresence(Guid AttendanceId, TrustSubjectRef Subject);

/// <summary>
/// Draws a visit from the membership that admitted each person present, at the moment the occurrence
/// seals (#3120, owner ruling 2026-07-20: «визит списывается при закрытии»).
///
/// <para><b>Why a port, and why it is called by the seal HANDLERS rather than by the aggregate or by an
/// event.</b> Attendance may not reference Memberships or Booking, so the resolution lives in the
/// composition root (#1904) behind this contract. It is emphatically NOT hung on the
/// <c>OccurrenceSealed</c> domain event: there is no dispatcher (#2544, and every mapping
/// <c>Ignore()</c>s DomainEvents), so that version would compile, pass its tests, and silently never
/// spend a visit. #3105 recorded that trap after it nearly happened during #3096 — here it would cost
/// real money instead of nothing.</para>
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
    /// Called AFTER the seal is durable. Consumption never precedes it: a class that failed to seal must
    /// charge nobody, whereas a seal whose consumption failed is recoverable — a retry redraws, and the
    /// unique index refuses the second draw.
    /// </summary>
    Task ConsumeAsync(
        TenantId tenantId,
        Guid slotId,
        IReadOnlyList<SealedPresence> present,
        CancellationToken cancellationToken);
}
