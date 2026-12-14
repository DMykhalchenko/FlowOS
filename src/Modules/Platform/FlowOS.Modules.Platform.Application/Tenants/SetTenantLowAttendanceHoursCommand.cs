// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;

namespace FlowOS.Modules.Platform.Application.Tenants;

// #7677, D52-X90 — how many hours before a class the space reminds its leader and administrators that few are booked: one of 3, 6, 12, 24.
// Its own command, like the min-bookings default beside it, so saving another policy of the space never rewrites it.
public sealed record SetTenantLowAttendanceHoursCommand(TenantId TenantId, int Hours);

public sealed class SetTenantLowAttendanceHoursHandler
{
    private readonly ITenantRepository _repository;

    public SetTenantLowAttendanceHoursHandler(ITenantRepository repository) => _repository = repository;

    public async Task HandleAsync(SetTenantLowAttendanceHoursCommand command, CancellationToken cancellationToken)
    {
        var tenant = await _repository.FindAsync(command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("tenant.not_found");

        tenant.SetLowAttendanceWarningHours(command.Hours);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
