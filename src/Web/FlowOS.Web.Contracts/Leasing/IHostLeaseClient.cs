// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.HostLeases;
using FlowOS.Modules.Leasing.Domain.RentCharges;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Domain.Collaborations;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Leasing;

// #4646 — the Web-layer reach into DEC-098's consent lifecycle. Leasing itself learns no display name
// and no hall name: HallId travels through the aggregate as an opaque Guid (never Scheduling's HallId)
// and the grantee is a bare PlatformActorId, so both are resolved HERE, in the composition root, the
// same way RentChargeClient resolves a payer's name (#4642).
public interface IHostLeaseClient
{
    // The GRANTING studio's own leases — tenant-scoped, so this is the landlord's whole view.
    // Unwindowed on purpose: a venue holds a handful of leases, not the unbounded span a client
    // roster has, and the repository carries no window of its own.
    Task<IReadOnlyList<HostLeaseDto>> GetForStudioAsync(TenantId studioTenantId, CancellationToken cancellationToken);

    // The GRANTEE's own view, across every venue that has offered them space — keyed on the actor and
    // deliberately NOT on a tenant (a teacher leasing from three studios is the normal case).
    Task<IReadOnlyList<HostLeaseDto>> GetForGranteeAsync(PlatformActorId granteeActorId, CancellationToken cancellationToken);

    // Whom a studio can offer a hall to. The DOMAIN accepts any actor (HostLease.Propose requires no
    // collaboration — #4626 was explicit that the two correlate without a foreign key); this narrowing
    // to the studio's own collaborators is the FORM's, because a picker over every actor on the
    // platform is not a picker.
    Task<IReadOnlyList<LeaseCandidate>> GetLeaseCandidatesAsync(TenantId studioTenantId, CancellationToken cancellationToken);

    Task<HostLeaseId> ProposeAsync(
        TenantId studioTenantId,
        PlatformActorId granteeActorId,
        Guid? hallId,
        DateTimeOffset effectiveFromUtc,
        DateTimeOffset effectiveToUtc,
        long rateKopecks,
        CancellationToken cancellationToken);

    // Accept/Decline carry the ACTING actor, and the handler refuses a lease offered to anyone else
    // (DEC-032/DEC-098). The row is tenant-owned by the studio, so tenant scope alone cannot express
    // "the other party agreed" — passing the actor through is the enforcement, not a formality.
    // Both return the row READ BACK after the transition, carrying the STUDIO's name — the grantee's
    // surface renders whose venue it is, and that is the name it already had on screen.
    Task<HostLeaseDto> AcceptAsync(TenantId studioTenantId, HostLeaseId id, PlatformActorId granteeActorId, CancellationToken cancellationToken);

    Task<HostLeaseDto> DeclineAsync(TenantId studioTenantId, HostLeaseId id, PlatformActorId granteeActorId, CancellationToken cancellationToken);

    // Withdraw/End are the STUDIO's, and tenant scope IS the whole authorisation there. Both return the
    // row READ BACK after the transition (the RentChargeClient precedent), so the caller renders what the
    // store holds rather than the outcome it expected.
    Task<HostLeaseDto> WithdrawAsync(TenantId studioTenantId, HostLeaseId id, CancellationToken cancellationToken);

    Task<HostLeaseDto> EndAsync(TenantId studioTenantId, HostLeaseId id, string reasonCode, CancellationToken cancellationToken);

    // #6328 — the classes the grant was used for. A paid lease: the classes its rent charges were raised for,
    // each with that charge. A free lease raises none (DEC-096), so its classes are read off the slot's own
    // owner, tenant, hall and start (GetLeasedSlotsInWindowQuery) and carry no charge.
    Task<IReadOnlyList<LeaseClassDto>> GetClassesAsync(HostLeaseDto lease, CancellationToken cancellationToken);
}

// The Web-layer read shape of a HostLease. StudioName/GranteeDisplayName are populated by whichever
// side asked (the studio already knows its own name; the grantee already knows theirs) — never both,
// so a caller does not read a name nobody resolved as if it were real. Same rule RentChargeDto states.
public sealed record HostLeaseDto(
    Guid Id,
    Guid StudioTenantId,
    string StudioName,
    Guid GranteeActorId,
    string GranteeDisplayName,
    Guid? HallId,
    string? HallName,
    DateTimeOffset EffectiveFromUtc,
    DateTimeOffset EffectiveToUtc,
    long RateKopecks,
    string Status,
    DateTimeOffset ProposedAt,
    DateTimeOffset? AcceptedAt,
    DateTimeOffset? TerminatedAt,
    string? EndReasonCode,
    // #6328 — the counterparty's public page, populated by the same side that populates its name and null
    // whenever that page would refuse the reader (an inactive profile or studio): the sheet renders a link
    // only when one of these is set.
    string? GranteeProfileSlug = null,
    string? StudioSlug = null,
    // #11645 — the price taken when the rental that made this lease was confirmed; null for a lease that came from a proposal, whose own RateKopecks is the term.
    long? RentalPriceKopecks = null)
{
    // #5571 — mirrors `HostLease.AuthorisesAt` (Leasing domain, `HostLease.cs`) EXACTLY, boundary
    // included (`nowUtc < EffectiveToUtc`, not `<=` — expiry is a read, never a stored transition,
    // DEC-098). A caller predicting ownership off this DTO — a UI note, never a create decision, which
    // stays `HostLeaseOwnership.ResolveAsync`'s alone to make — must agree with the domain at the one
    // instant that is easiest to get backwards: the lease's own last live second.
    public bool AuthorisesAt(DateTimeOffset nowUtc, Guid? hallId) =>
        Status == "Active"
        && nowUtc >= EffectiveFromUtc
        && nowUtc < EffectiveToUtc
        && (HallId is null || HallId == hallId);
}

public sealed record LeaseCandidate(Guid ActorId, string DisplayName);
