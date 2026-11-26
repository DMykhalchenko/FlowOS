// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.PlatformAdmin;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Platform.Infrastructure.PlatformAdmin;

public sealed class PlatformAdminAccountsRepository : IPlatformAdminAccountsRepository
{
    private readonly PlatformDbContext _context;

    public PlatformAdminAccountsRepository(PlatformDbContext context) => _context = context;

    public async Task<NewAccountCounts> CountRegisteredAsync(
        DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken)
    {
        var stamped = _context.Users.Where(u => u.CreatedAtUtc != null);
        var inWindow = stamped.Where(u => u.CreatedAtUtc >= fromUtc && u.CreatedAtUtc <= toUtc);

        var total = await inWindow.CountAsync(cancellationToken).ConfigureAwait(false);
        var withoutPhone = await inWindow
            .CountAsync(u => u.PhoneNumber == null || u.PhoneNumber == string.Empty, cancellationToken)
            .ConfigureAwait(false);
        var since = await stamped.MinAsync(u => u.CreatedAtUtc, cancellationToken).ConfigureAwait(false);

        return new NewAccountCounts(total, withoutPhone, since);
    }
}
