// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Platform.Application.Tenants;

// D52-B1 / #10300 — the «cancel if too few bookings» rule the studio's create form opens with. Both values, or neither to clear;
// its own command so saving the format and room link (SetTenantClassDefaultsCommand, which replaces its pair) never wipes it.
public sealed record SetTenantMinBookingsDefaultCommand(TenantId TenantId, int? MinBookings, int? HoursBefore);

public sealed class SetTenantMinBookingsDefaultHandler
{
    private readonly ITenantRepository _repository;

    public SetTenantMinBookingsDefaultHandler(ITenantRepository repository) => _repository = repository;

    public async Task HandleAsync(SetTenantMinBookingsDefaultCommand command, CancellationToken cancellationToken)
    {
        var tenant = await _repository.FindAsync(command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("tenant.not_found");

        tenant.SetDefaultMinBookingsRule(command.MinBookings, command.HoursBefore);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
