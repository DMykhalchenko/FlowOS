// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.PlatformAdmin;
using FlowOS.Modules.Platform.Domain.SignInProviders;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Platform.Infrastructure.PlatformAdmin;

public sealed class PlatformAdminSignInProviderRepository : IPlatformAdminSignInProviderRepository
{
    private readonly PlatformDbContext _db;

    public PlatformAdminSignInProviderRepository(PlatformDbContext db) => _db = db;

    public async Task<int?> CountActiveSpacesEnabledAsync(SignInProviderKind provider, CancellationToken cancellationToken)
    {
        var active = _db.Tenants.AsNoTracking().Where(t => t.Status == TenantStatus.Active);
        return provider switch
        {
            SignInProviderKind.Google => await active.CountAsync(t => t.IsGoogleSignInEnabled, cancellationToken).ConfigureAwait(false),
            SignInProviderKind.Facebook => await active.CountAsync(t => t.IsFacebookSignInEnabled, cancellationToken).ConfigureAwait(false),
            _ => null,
        };
    }
}
