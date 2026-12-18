// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Aggregates;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Notifications.Infrastructure.Persistence;

public sealed class WalletPassRepository : IWalletPassRepository
{
    private readonly NotificationsDbContext _db;

    public WalletPassRepository(NotificationsDbContext db) => _db = db;

    public Task<WalletPass?> FindByBookingAsync(Guid bookingRef, CancellationToken cancellationToken)
        => _db.WalletPasses.FirstOrDefaultAsync(p => p.BookingRef == bookingRef, cancellationToken);

    public Task<WalletPass?> FindBySerialAsync(string serial, CancellationToken cancellationToken)
        => _db.WalletPasses.FirstOrDefaultAsync(p => p.Serial == serial, cancellationToken);

    public Task AddAsync(WalletPass pass, CancellationToken cancellationToken)
    {
        _db.WalletPasses.Add(pass);
        return Task.CompletedTask;
    }

    public async Task RemoveForBookingAsync(Guid bookingRef, CancellationToken cancellationToken)
    {
        var pass = await FindByBookingAsync(bookingRef, cancellationToken).ConfigureAwait(false);
        if (pass is not null)
            _db.WalletPasses.Remove(pass);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => _db.SaveChangesAsync(cancellationToken);
}
