// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Domain.Events;

namespace FlowOS.Modules.Leasing.Domain.HostLeases;

// A venue's time-bound grant: "you may create events here, in this hall, until this date, and they are
// yours" (DEC-094 rule 2, shaped by DEC-098).
//
// It is NOT an extension of StudioCollaboration, and the reason is measured rather than stylistic: read
// 2026-08-27 that aggregate carries `Id, TenantId, PractitionerActorId, ProfileId, Status, PorukaGranted,
// TargetStudioInstructorId` and nothing else — no time bound, no hall, no rate, no create-authority.
// "Extend the collaboration, it already has scope" is the obvious first proposal precisely because three
// documents said it had scope; it does not. The two correlate by sharing (TenantId, GranteeActorId), never
// by a foreign key: a one-off masterclass rental needs no collaboration, and teaching a class the studio
// owns needs no lease.
//
// ITenantOwned on the STUDIO GRANTING the space — the same direction RentCharge takes, and for the same
// reason: the venue is the tenant-scoped party and the grantee is the one who may have no tenant at all.
public sealed class HostLease : ITenantOwned, IHasDomainEvents
{
    private readonly List<object> _domainEvents = [];

    public HostLeaseId Id { get; private set; }
    public TenantId TenantId { get; private set; }

    // Deliberately NOT generalised to a (Kind, Id) subject the way RentPayer/SlotOwner/ConnectionOwner
    // are: a studio needs no grant to create events at its own venue (it is already the default
    // SlotOwner), so the grantee is always a platform actor from outside the tenant. Generalising a
    // field with one real case is the abstraction-with-no-second-case DEC-096's rejected alternatives
    // warn against.
    public PlatformActorId GranteeActorId { get; private set; }

    // The space the grant covers; null means every hall the studio holds. A raw Guid, never Scheduling's
    // HallId — Leasing must not reference a sibling module, so this travels opaquely and is compared,
    // never interpreted (the same discipline StudioCollaboration.TargetStudioInstructorId uses).
    public Guid? HallId { get; private set; }

    public DateTimeOffset EffectiveFromUtc { get; private set; }
    public DateTimeOffset EffectiveToUtc { get; private set; }

    // The rent term, carried by the lease rather than referenced (DEC-098). A RentCharge raised under
    // this lease reads it ONCE, at the moment the charge is raised, and copies it — the same
    // fixed-at-the-moment-of-the-fact discipline Order.Payee uses. There is no mutator in v1: changing
    // the rate means ending this lease and proposing another, so no charge already issued can be
    // retroactively repriced.
    //
    // Zero is legal and means the venue is hosting for free. That is NOT the same as a waived charge: a
    // free lease raises no obligation at all, while a waiver forgives a real one and keeps the amount
    // that was given up visible.
    public long RateKopecks { get; private set; }

    public HostLeaseStatus Status { get; private set; }

    public DateTimeOffset ProposedAt { get; private set; }
    public DateTimeOffset? AcceptedAt { get; private set; }
    public DateTimeOffset? TerminatedAt { get; private set; }
    public string? EndReasonCode { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();

    public void ClearDomainEvents() => _domainEvents.Clear();

    // Required by EF Core for materialization.
    private HostLease() { }

    private HostLease(
        HostLeaseId id,
        TenantId tenantId,
        PlatformActorId granteeActorId,
        Guid? hallId,
        DateTimeOffset effectiveFromUtc,
        DateTimeOffset effectiveToUtc,
        long rateKopecks,
        DateTimeOffset now)
    {
        Id = id;
        TenantId = tenantId;
        GranteeActorId = granteeActorId;
        HallId = hallId;
        EffectiveFromUtc = effectiveFromUtc;
        EffectiveToUtc = effectiveToUtc;
        RateKopecks = rateKopecks;
        Status = HostLeaseStatus.Proposed;
        ProposedAt = now;
    }

    // The STUDIO proposes; only the practitioner can turn this into a grant (DEC-032, DEC-098). A venue
    // can no more impose a lease on a teacher than a studio can claim one via LinkedActorId — and a
    // teacher cannot self-grant either, since the party who must honour the rate is the one offering it.
    public static HostLease Propose(
        TenantId tenantId,
        PlatformActorId granteeActorId,
        Guid? hallId,
        DateTimeOffset effectiveFromUtc,
        DateTimeOffset effectiveToUtc,
        long rateKopecks,
        DateTimeOffset now,
        TimeZoneInfo? studioZone = null)
    {
        var lease = Create(tenantId, granteeActorId, hallId, effectiveFromUtc, effectiveToUtc, rateKopecks, now, studioZone);

        lease.AddDomainEvent(new HostLeaseProposed(
            lease.Id, tenantId, granteeActorId, hallId, effectiveFromUtc, effectiveToUtc, rateKopecks, now));

        return lease;
    }

    // The rules a lease is born under, whoever the grant comes from. Raises nothing: what a creation MEANS — an offer to answer (Propose) or an agreed window (GrantForRental) — is the caller's to say.
    private static HostLease Create(
        TenantId tenantId,
        PlatformActorId granteeActorId,
        Guid? hallId,
        DateTimeOffset effectiveFromUtc,
        DateTimeOffset effectiveToUtc,
        long rateKopecks,
        DateTimeOffset now,
        TimeZoneInfo? studioZone)
    {
        if (granteeActorId.Value == Guid.Empty)
            throw new InvalidOperationException("host_lease.grantee_required");

        if (effectiveToUtc <= effectiveFromUtc)
            throw new InvalidOperationException("host_lease.invalid_window");

        EnsureWindowIsWithinReach(effectiveFromUtc, effectiveToUtc, now, studioZone ?? TimeZoneInfo.Utc);

        if (rateKopecks < 0)
            throw new InvalidOperationException("host_lease.rate_negative");

        if (hallId == Guid.Empty)
            throw new InvalidOperationException("host_lease.hall_required");

        return new HostLease(
            HostLeaseId.New(), tenantId, granteeActorId, hallId, effectiveFromUtc, effectiveToUtc, rateKopecks, now);
    }

    // #7337 / DEC-228 — a grant that BOTH sides already agreed to: the teacher asked for the window (HallRentalRequest) and the
    // landlord confirmed it, so there is no offer to answer: it is born Active and raises HostLeaseActivated only — the Scheduling
    // projection hears it and the teacher may create a class in the window. It raises NO HostLeaseProposed (#11645): that event is the
    // offer, and its notification asks the teacher to accept or decline, which this grant has no way to do. The rate is carried by the request, not by this lease (see
    // HallRentalRequest.Confirm), so it is zero here: a rented window is billed ONCE, as a charge on the window (D18-C1,
    // DEC-237), and a per-class rate on this lease would bill the same hour again at ScheduleCreated.
    public static HostLease GrantForRental(
        TenantId tenantId,
        PlatformActorId granteeActorId,
        Guid hallId,
        DateTimeOffset windowFromUtc,
        DateTimeOffset windowToUtc,
        DateTimeOffset now,
        TimeZoneInfo? studioZone = null)
    {
        if (hallId == Guid.Empty)
            throw new InvalidOperationException("host_lease.hall_required");

        var lease = Create(tenantId, granteeActorId, hallId, windowFromUtc, windowToUtc, rateKopecks: 0, now, studioZone);
        lease.Activate(now, forRentalWindow: true);
        return lease;
    }

    // How far ahead a lease may reach, counted on the studio calendar (#6843, owner ruling 2026-10-02).
    private const int MaxHorizonMonths = 6;

    // «Past» is a studio CALENDAR DAY question, not an instant one: a window the form submits as «from
    // today» starts at the studio's start of day, which is already behind `now`, and must stay legal.
    // The zone is the caller's (the domain holds none — DEC-094 keeps one studio zone, StudioTime), and
    // null reads days as UTC days.
    internal static void EnsureWindowIsWithinReach(
        DateTimeOffset fromUtc, DateTimeOffset toUtc, DateTimeOffset now, TimeZoneInfo zone)
    {
        var today = TimeZoneInfo.ConvertTime(now, zone).Date;

        if (fromUtc < StartOfDayUtc(today, zone) || toUtc <= now)
            throw new InvalidOperationException("host_lease.window_in_past");

        // The window is end-exclusive at the start of the day AFTER the last day.
        if (toUtc > StartOfDayUtc(today.AddMonths(MaxHorizonMonths).AddDays(1), zone))
            throw new InvalidOperationException("host_lease.window_too_far");
    }

    private static DateTimeOffset StartOfDayUtc(DateTime studioDay, TimeZoneInfo zone)
    {
        var wall = DateTime.SpecifyKind(studioDay.Date, DateTimeKind.Unspecified);
        return new DateTimeOffset(wall, zone.GetUtcOffset(wall)).ToUniversalTime();
    }

    // ONE acceptance takes the whole grant — the window, the hall and the rate together (DEC-098). No
    // requirement asks for partial acceptance, and splitting rate-consent from scope-consent would be a
    // second state machine answering a question nobody posed.
    public void Accept(DateTimeOffset now) => Activate(now, forRentalWindow: false);

    // #7918 / DEC-362 — the event says whether its window is a RENTAL (the hours were asked for and confirmed, so the hall is taken for
    // exactly them) or a standing grant (leave to create classes over weeks, which takes no hour by itself). Nothing stores the flag:
    // it is fixed by the one door that raises the event, and Scheduling keeps it from there.
    private void Activate(DateTimeOffset now, bool forRentalWindow)
    {
        RequireProposed();

        Status = HostLeaseStatus.Active;
        AcceptedAt = now;
        AddDomainEvent(new HostLeaseActivated(
            Id, TenantId, GranteeActorId, HallId, EffectiveFromUtc, EffectiveToUtc, RateKopecks, forRentalWindow, now));
    }

    public void Decline(DateTimeOffset now)
    {
        RequireProposed();

        Status = HostLeaseStatus.Declined;
        TerminatedAt = now;
        AddDomainEvent(new HostLeaseDeclined(Id, TenantId, GranteeActorId, now));
    }

    public void Withdraw(DateTimeOffset now)
    {
        RequireProposed();

        Status = HostLeaseStatus.Withdrawn;
        TerminatedAt = now;
        AddDomainEvent(new HostLeaseWithdrawn(Id, TenantId, GranteeActorId, now));
    }

    // Ending strips no ownership already written: a SlotOwner is fixed at slot creation exactly as
    // Order.Payee is fixed at booking confirmation (#4544), so this only stops authorising the NEXT
    // create (DEC-098).
    public void End(string reasonCode, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(reasonCode))
            throw new InvalidOperationException("host_lease.reason_code_required");

        if (Status is not (HostLeaseStatus.Proposed or HostLeaseStatus.Active))
            throw new InvalidOperationException("host_lease.already_terminal");

        Status = HostLeaseStatus.Ended;
        TerminatedAt = now;
        EndReasonCode = reasonCode;
        AddDomainEvent(new HostLeaseEnded(Id, TenantId, GranteeActorId, HallId, reasonCode, now));
    }

    // Expiry is a READ, never a stored transition (DEC-098). A hall of null authorises every hall the
    // studio holds; a named hall authorises only itself.
    public bool AuthorisesAt(DateTimeOffset nowUtc, Guid? hallId) =>
        IsLiveAt(nowUtc) && (HallId is null || HallId == hallId);

    // "Live" without the hall: the grantee currently holds SOME grant from this studio. What a public page
    // asks when it lists who rents here (#6793), as opposed to AuthorisesAt's "may they create in THIS hall".
    public bool IsLiveAt(DateTimeOffset nowUtc) =>
        Status == HostLeaseStatus.Active
        && nowUtc >= EffectiveFromUtc
        && nowUtc < EffectiveToUtc;

    private void RequireProposed()
    {
        if (Status != HostLeaseStatus.Proposed)
            throw new InvalidOperationException("host_lease.not_proposed");
    }

    private void AddDomainEvent(object domainEvent) => _domainEvents.Add(domainEvent);
}
