// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.PlatformAdmin;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Platform.Infrastructure.PlatformAdmin;

public sealed class PlatformAdminSmsRepository : IPlatformAdminSmsRepository
{
    private readonly PlatformDbContext _context;

    public PlatformAdminSmsRepository(PlatformDbContext context) => _context = context;

    public Task<int> CountIssuedAsync(DateTimeOffset fromUtc, DateTimeOffset toUtc, CancellationToken cancellationToken) =>
        _context.PhoneVerificationCodes
            .Where(c => c.CreatedAtUtc >= fromUtc && c.CreatedAtUtc <= toUtc)
            .CountAsync(cancellationToken);

    public Task<DateTimeOffset?> LastIssuedAtAsync(CancellationToken cancellationToken) =>
        _context.PhoneVerificationCodes.MaxAsync(c => (DateTimeOffset?)c.CreatedAtUtc, cancellationToken);
}
