// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Identity;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Platform.Infrastructure.Identity;

public sealed class PhoneVerificationCodeRepository : IPhoneVerificationCodeRepository
{
    private readonly PlatformDbContext _context;
    public PhoneVerificationCodeRepository(PlatformDbContext context) => _context = context;

    public async Task AddAsync(PhoneVerificationCode code, CancellationToken cancellationToken) =>
        await _context.PhoneVerificationCodes.AddAsync(code, cancellationToken).ConfigureAwait(false);

    public Task<PhoneVerificationCode?> FindLatestAsync(AccountPhoneKey phone, CancellationToken cancellationToken) =>
        _context.PhoneVerificationCodes
            .Where(c => c.Phone == phone)
            .OrderByDescending(c => c.CreatedAtUtc)
            .FirstOrDefaultAsync(cancellationToken);

    public Task SaveChangesAsync(CancellationToken cancellationToken) =>
        _context.SaveChangesAsync(cancellationToken);
}
