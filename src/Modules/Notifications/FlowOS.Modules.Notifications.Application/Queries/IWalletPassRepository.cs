// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Domain.Aggregates;

namespace FlowOS.Modules.Notifications.Application.Queries;

// The platform store of Wallet passes (#10876). No tenant filter by design: a pass is reached by its booking, or by the serial the pass file carries.
public interface IWalletPassRepository
{
    Task<WalletPass?> FindByBookingAsync(Guid bookingRef, CancellationToken cancellationToken);

    Task<WalletPass?> FindBySerialAsync(string serial, CancellationToken cancellationToken);

    Task AddAsync(WalletPass pass, CancellationToken cancellationToken);

    // The pass and its devices go with the booking (ADR-0030 §4).
    Task RemoveForBookingAsync(Guid bookingRef, CancellationToken cancellationToken);

    Task SaveChangesAsync(CancellationToken cancellationToken);
}
