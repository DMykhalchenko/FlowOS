// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Application.Queries;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Leasing;

// #8126 (premises wizard step 5, #7359, DEC-224 D16-S5) — the Web-layer reach into a studio's RentalTerms and the rentable-halls quota. Leasing holds
// the rules; this client only carries a form's values to them and a read back, and resolves every handler per operation from a fresh child scope
// (ADR-0014): a Blazor circuit shares one DbContext among the components on screen, and a wizard reading the quota while its parent saves would race on it.
public interface IRentalTermsClient
{
    // The terms that apply to a hall (null = the studio's default), or null when the studio never set any — which reads as «not for rent».
    Task<RentalTermsDto?> GetAsync(TenantId landlordTenantId, Guid? hallId, CancellationToken cancellationToken);

    // «Залів для оренди · 1 з 1 · Pro — без ліміту»: the limit (null for Pro) and the studio's rentable halls, counted as the guard counts them.
    Task<RentableHallQuotaDto> GetQuotaAsync(TenantId landlordTenantId, CancellationToken cancellationToken);

    // The same row for a space that does not exist yet (the «Новий простір» path): the free plan's limit and no halls.
    Task<RentableHallQuotaDto> GetNewSpaceQuotaAsync(CancellationToken cancellationToken);

    // An upsert on (studio, hall). Refusals are the domain's typed codes (platform.quota_exceeded.rentable_halls, schedule.hall_not_found, the
    // rental_terms.* bounds), thrown as InvalidOperationException for the caller to put at its field. Returns the row read back.
    Task<RentalTermsDto> SaveAsync(TenantId landlordTenantId, RentalTermsForm input, CancellationToken cancellationToken);

    // The studio's halls that are for rent, the oldest first — to name them next to the limit (NewSpaceQuota).
    Task<IReadOnlyList<Guid>> GetRentableHallIdsAsync(TenantId landlordTenantId, CancellationToken cancellationToken);

    // DEC-376 — asks whether these terms would be accepted for a hall that does not exist yet, and writes nothing. Throws the same typed refusals SaveAsync does.
    Task CheckForNewHallAsync(TenantId landlordTenantId, RentalTermsForm input, CancellationToken cancellationToken);
}
