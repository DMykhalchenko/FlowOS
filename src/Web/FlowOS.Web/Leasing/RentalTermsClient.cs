// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.Rentals;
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

    // An upsert on (studio, hall). Refusals are the domain's typed codes (platform.quota_exceeded.rentable_halls, schedule.hall_not_found, the
    // rental_terms.* bounds), thrown as InvalidOperationException for the caller to put at its field. Returns the row read back.
    Task<RentalTermsDto> SaveAsync(TenantId landlordTenantId, RentalTermsInput input, CancellationToken cancellationToken);
}

// What the wizard's step 5 sends. The confirmation travels as its name, like every enum the Web hands across the wire.
public sealed record RentalTermsInput(
    Guid? HallId,
    long HourPriceKopecks,
    long EveningPriceKopecks,
    TimeOnly EveningFrom,
    int EveningToMinutes,
    bool WeekendAllDayEvening,
    string Confirmation,
    int FreeCancelHours,
    IReadOnlyList<Guid> FreeForActorIds,
    IReadOnlyList<RentalDaySpanDto> Hours,
    bool IsRentable);

public sealed class RentalTermsClient : IRentalTermsClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public RentalTermsClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<RentalTermsDto?> GetAsync(TenantId landlordTenantId, Guid? hallId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<GetRentalTermsHandler>()
            .HandleAsync(new GetRentalTermsQuery(landlordTenantId, hallId), cancellationToken).ConfigureAwait(false);
    }

    public async Task<RentableHallQuotaDto> GetQuotaAsync(TenantId landlordTenantId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();

        return await scope.ServiceProvider.GetRequiredService<GetRentableHallQuotaHandler>()
            .HandleAsync(new GetRentableHallQuotaQuery(landlordTenantId), cancellationToken).ConfigureAwait(false);
    }

    public async Task<RentalTermsDto> SaveAsync(TenantId landlordTenantId, RentalTermsInput input, CancellationToken cancellationToken)
    {
        if (!Enum.TryParse<ConfirmationMode>(input.Confirmation, ignoreCase: false, out var confirmation) || !Enum.IsDefined(confirmation))
            throw new InvalidOperationException("rental_terms.confirmation_invalid");

        var hours = RentalHours.Of(input.Hours.Select(h => (h.Day, h.FromMinutes, h.ToMinutes)));

        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        await sp.GetRequiredService<SetRentalTermsHandler>().HandleAsync(
            new SetRentalTermsCommand(
                landlordTenantId, input.HallId, input.HourPriceKopecks, input.EveningPriceKopecks, input.EveningFrom,
                input.EveningToMinutes, input.WeekendAllDayEvening, confirmation, input.FreeCancelHours, input.FreeForActorIds,
                hours, input.IsRentable),
            cancellationToken).ConfigureAwait(false);

        // Read back what the store holds, in the same scope's fresh read: the caller renders the row, not the outcome it expected.
        return (await sp.GetRequiredService<GetRentalTermsHandler>()
            .HandleAsync(new GetRentalTermsQuery(landlordTenantId, input.HallId), cancellationToken).ConfigureAwait(false))!;
    }
}
