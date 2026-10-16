// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.Rentals;

namespace FlowOS.Modules.Leasing.Application.Commands;

public sealed record SetRentalTermsCommand(
    TenantId LandlordTenantId,
    Guid? HallId,
    long HourPriceKopecks,
    long EveningPriceKopecks,
    TimeOnly EveningFrom,
    ConfirmationMode Confirmation,
    int FreeCancelHours,
    IReadOnlyCollection<Guid> FreeForActorIds,
    bool IsRentable);

public sealed class SetRentalTermsHandler
{
    private readonly IRentalTermsRepository _terms;
    private readonly TimeProvider _clock;

    public SetRentalTermsHandler(IRentalTermsRepository terms, TimeProvider clock)
    {
        _terms = terms;
        _clock = clock;
    }

    // An upsert on (landlord, hall): the host edits one form, and there is never a second row for it. Two
    // concurrent FIRST saves race on the unique index and the loser gets the DbUpdateException — nothing here
    // retries it, and a host pressing Save twice is the caller's to re-run, which then takes the Update branch.
    // Two concurrent saves of an existing row are last-writer-wins: the form is replaced whole.
    public async Task<RentalTerms> HandleAsync(SetRentalTermsCommand command, CancellationToken cancellationToken)
    {
        var now = _clock.GetUtcNow();
        var existing = await _terms.FindExactAsync(command.LandlordTenantId, command.HallId, cancellationToken);

        if (existing is not null)
        {
            existing.Update(
                command.HourPriceKopecks, command.EveningPriceKopecks, command.EveningFrom, command.Confirmation,
                command.FreeCancelHours, command.FreeForActorIds, command.IsRentable, now);
            await _terms.SaveChangesAsync(cancellationToken);
            return existing;
        }

        var created = RentalTerms.Create(
            command.LandlordTenantId, command.HallId, command.HourPriceKopecks, command.EveningPriceKopecks,
            command.EveningFrom, command.Confirmation, command.FreeCancelHours, command.FreeForActorIds,
            command.IsRentable, now);

        await _terms.AddAsync(created, cancellationToken);
        await _terms.SaveChangesAsync(cancellationToken);
        return created;
    }
}
