// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.Rentals;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Leasing;

/// <summary>
/// What the hall edit sheet's block «Оренда» shows (D16-S7, boards VenuesEditRent*). Prices are kopecks, 0 when the hall has no row of its own;
/// <paramref name="Limit"/> is null for Pro, and <paramref name="RentableHallIds"/> are the studio's halls that are for rent now.
/// </summary>
public sealed record HallRentState(
    bool IsRentable,
    long HourKopecks,
    long EveningKopecks,
    TimeOnly EveningFrom,
    int EveningToMinutes,
    bool StudioHasRules,
    OperatingMode Mode,
    int? Limit,
    IReadOnlyList<Guid> RentableHallIds);

/// <summary>
/// Turns hourly rent on and off for a hall that already exists (#13162, D16-S7, D16-M9). Leasing keeps the rules and the tariff quota
/// (D16-M7, <c>SetRentalTermsHandler</c>); this client only carries the sheet's values to them, and resolves every handler per operation from a
/// fresh child scope (ADR-0014).
/// </summary>
public interface IHallRentClient
{
    Task<HallRentState> GetAsync(TenantId landlordTenantId, Guid hallId, CancellationToken cancellationToken);

    /// <summary>
    /// Saves the hall's rent. The first turn-on in a space with no rental rules writes the wizard's defaults as the studio's row first (DEC-381); a
    /// space in «Свій розклад» becomes «Обидва» once the rental is saved (D16-M9). Turning rent off changes no mode. Refusals are the domain's typed
    /// codes (<c>platform.quota_exceeded.rentable_halls</c>, <c>schedule.hall_not_found</c>, <c>rental_terms.*</c>), thrown as InvalidOperationException.
    /// </summary>
    Task SaveAsync(TenantId landlordTenantId, Guid hallId, bool rentable, long hourKopecks, long eveningKopecks, CancellationToken cancellationToken);
}

public sealed class HallRentClient : IHallRentClient
{
    // The wizard's own values (PremisesStepFive, PremisesHoursChoice.Daily): what a space that never stated rules gets.
    internal const int DefaultFreeCancelHours = 24;
    internal const int DefaultOpenFromMinutes = 8 * 60;
    internal const int DefaultOpenToMinutes = 22 * 60;

    private readonly IServiceScopeFactory _scopeFactory;

    public HallRentClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<HallRentState> GetAsync(TenantId landlordTenantId, Guid hallId, CancellationToken cancellationToken)
    {
        var hall = await ReadTermsAsync(landlordTenantId, hallId, cancellationToken).ConfigureAwait(false);
        var studio = await ReadTermsAsync(landlordTenantId, null, cancellationToken).ConfigureAwait(false);
        var window = studio ?? hall;

        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var quota = await sp.GetRequiredService<GetRentableHallQuotaHandler>()
            .HandleAsync(new GetRentableHallQuotaQuery(landlordTenantId), cancellationToken).ConfigureAwait(false);
        var ids = await sp.GetRequiredService<GetRentableHallIdsHandler>()
            .HandleAsync(new GetRentableHallIdsQuery(landlordTenantId), cancellationToken).ConfigureAwait(false);
        var profile = await sp.GetRequiredService<GetPremisesProfileHandler>()
            .HandleAsync(new GetPremisesProfileQuery(landlordTenantId), cancellationToken).ConfigureAwait(false);

        var own = hall is { IsOwnRow: true };
        return new HallRentState(
            own && hall!.IsRentable,
            own ? hall!.HourPriceKopecks : 0,
            own ? hall!.EveningPriceKopecks : 0,
            window?.EveningFrom ?? RentalTerms.DefaultEveningFrom,
            window?.EveningToMinutes ?? RentalTerms.DefaultEveningToMinutes,
            studio is not null,
            profile.Mode,
            quota.Limit,
            ids);
    }

    public async Task SaveAsync(
        TenantId landlordTenantId, Guid hallId, bool rentable, long hourKopecks, long eveningKopecks, CancellationToken cancellationToken)
    {
        var studio = await ReadTermsAsync(landlordTenantId, null, cancellationToken).ConfigureAwait(false);
        var own = await ReadTermsAsync(landlordTenantId, hallId, cancellationToken).ConfigureAwait(false) is { IsOwnRow: true } row ? row : null;

        // A hall that never had rent and is not being given any has nothing to write.
        if (!rentable && own is null)
            return;

        if (studio is null)
        {
            studio = DefaultStudioRow();
            await WriteAsync(studio.ToForm(null, false), landlordTenantId, cancellationToken).ConfigureAwait(false);
        }

        // The hall's row takes everything but its two prices and the switch from the studio's row (DEC-381), which is what the handler does with them.
        var hour = rentable ? hourKopecks : own?.HourPriceKopecks ?? 0;
        var evening = rentable ? eveningKopecks : own?.EveningPriceKopecks ?? 0;
        var form = studio.ToForm(hallId, rentable) with { HourPriceKopecks = hour, EveningPriceKopecks = evening };
        await WriteAsync(form, landlordTenantId, cancellationToken).ConfigureAwait(false);

        if (rentable)
            await MoveToBothAsync(landlordTenantId, cancellationToken).ConfigureAwait(false);
    }

    private async Task<RentalTermsDto?> ReadTermsAsync(TenantId tenant, Guid? hallId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<GetRentalTermsHandler>()
            .HandleAsync(new GetRentalTermsQuery(tenant, hallId), cancellationToken).ConfigureAwait(false);
    }

    private async Task WriteAsync(RentalTermsForm form, TenantId tenant, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<SetRentalTermsHandler>()
            .HandleAsync(form.ToCommand(tenant), cancellationToken).ConfigureAwait(false);
    }

    // D16-M9: the space works by its own schedule only, and a hall for rent is a second way it works.
    private async Task MoveToBothAsync(TenantId tenant, CancellationToken cancellationToken)
    {
        var profile = await ReadProfileAsync(tenant, cancellationToken).ConfigureAwait(false);
        if (profile.Mode != OperatingMode.OwnSchedule)
            return;

        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<SetPremisesProfileHandler>()
            .HandleAsync(new SetPremisesProfileCommand(tenant, profile.Kind, OperatingMode.Both), cancellationToken).ConfigureAwait(false);
    }

    private async Task<PremisesProfileDto> ReadProfileAsync(TenantId tenant, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<GetPremisesProfileHandler>()
            .HandleAsync(new GetPremisesProfileQuery(tenant), cancellationToken).ConfigureAwait(false);
    }

    private static RentalTermsDto DefaultStudioRow() => new(
        null, true, 0, 0, RentalTerms.DefaultEveningFrom, RentalTerms.DefaultEveningToMinutes, false, nameof(ConfirmationMode.Manual),
        DefaultFreeCancelHours, [],
        [.. Enum.GetValues<DayOfWeek>().Select(d => new RentalDaySpanDto(d, DefaultOpenFromMinutes, DefaultOpenToMinutes))],
        false, RentalTerms.DefaultMinimumMinutes);
}

internal static class RentalTermsDtoForm
{
    // The row as a form again, for `hallId` (null: the studio's own row) and the given switch.
    public static RentalTermsForm ToForm(this RentalTermsDto terms, Guid? hallId, bool rentable) => new(
        hallId, terms.HourPriceKopecks, terms.EveningPriceKopecks, terms.EveningFrom, terms.EveningToMinutes, terms.WeekendAllDayEvening,
        terms.Confirmation, terms.FreeCancelHours, terms.FreeForActorIds, terms.Hours, rentable, terms.MinimumMinutes, terms.OwnScheduleWins);
}
