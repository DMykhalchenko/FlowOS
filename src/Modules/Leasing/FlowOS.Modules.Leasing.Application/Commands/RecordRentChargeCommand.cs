// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Leasing.Application.Queries;
using FlowOS.Modules.Leasing.Domain.HostLeases;
using FlowOS.Modules.Leasing.Domain.RentCharges;

namespace FlowOS.Modules.Leasing.Application.Commands;

// AmountKopecks is passed IN rather than read from the lease here: DEC-098 fixes the rate at the moment
// the charge is raised, and the caller — the composition root reacting to a rented occurrence — is what
// holds the lease. Leasing's own aggregate for that grant is #4626.
public sealed record RecordRentChargeCommand(
    TenantId LandlordTenantId,
    RentPayer Payer,
    HostLeaseId LeaseId,
    string OccurrenceRef,
    long AmountKopecks);

public sealed class RecordRentChargeHandler
{
    private readonly IRentChargeRepository _charges;
    private readonly TimeProvider _clock;

    public RecordRentChargeHandler(IRentChargeRepository charges, TimeProvider clock)
    {
        _charges = charges;
        _clock = clock;
    }

    // Idempotent on the occurrence, because the caller is an outbox handler and the outbox delivers at
    // least once: a redelivered "this occurrence was rented" must not put a second receivable on the
    // landlord's books. Returns the charge that now exists either way.
    public async Task<RentCharge> HandleAsync(RecordRentChargeCommand command, CancellationToken cancellationToken)
    {
        var existing = await _charges.FindByOccurrenceAsync(
            command.LandlordTenantId, command.OccurrenceRef, cancellationToken);

        if (existing is not null)
            return existing;

        var charge = RentCharge.Record(
            command.LandlordTenantId,
            command.Payer,
            command.LeaseId,
            command.OccurrenceRef,
            command.AmountKopecks,
            _clock.GetUtcNow());

        await _charges.AddAsync(charge, cancellationToken);
        await _charges.SaveChangesAsync(cancellationToken);

        return charge;
    }
}
