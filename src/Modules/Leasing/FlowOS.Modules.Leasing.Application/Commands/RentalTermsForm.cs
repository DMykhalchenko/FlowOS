// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.Rentals;

namespace FlowOS.Modules.Leasing.Application.Commands;

// What a form of the host's terms sends: the confirmation as its NAME and the hours as spans of whole minutes by weekday. The domain's own values are built
// HERE, so a client (the wizard, a later API) never duplicates the parsing or the typed refusals — an unknown confirmation is `rental_terms.confirmation_invalid`,
// a bad span is the domain's `rental_terms.hours_*`.
public sealed record RentalTermsForm(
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
    bool IsRentable,
    int MinimumMinutes = RentalTerms.StepMinutes,
    bool OwnScheduleWins = true)
{
    public SetRentalTermsCommand ToCommand(TenantId landlordTenantId)
    {
        if (!Enum.TryParse<ConfirmationMode>(Confirmation, ignoreCase: false, out var confirmation) || !Enum.IsDefined(confirmation))
            throw new InvalidOperationException(DomainErrorCodes.RentalTerms.ConfirmationInvalid);

        return new SetRentalTermsCommand(
            landlordTenantId, HallId, HourPriceKopecks, EveningPriceKopecks, EveningFrom, EveningToMinutes, WeekendAllDayEvening,
            confirmation, FreeCancelHours, FreeForActorIds, RentalHours.Of((Hours ?? []).Select(h => (h.Day, h.FromMinutes, h.ToMinutes))),
            IsRentable, MinimumMinutes, OwnScheduleWins);
    }
}
