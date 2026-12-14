// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.DeveloperPlatform.Application.Apps;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.DeveloperPlatform.Infrastructure.Persistence;

internal sealed class EfAppRegistrationRepository(DeveloperPlatformDbContext db) : IAppRegistrationRepository
{
    public Task<AppRegistration?> FindAsync(AppRegistrationId id, CancellationToken cancellationToken) =>
        db.AppRegistrations.Include(a => a.Versions).Include(a => a.Secrets).FirstOrDefaultAsync(a => a.Id == id, cancellationToken);

    public void Add(AppRegistration app) => db.AppRegistrations.Add(app);

    public Task SaveChangesAsync(CancellationToken cancellationToken) => db.SaveChangesAsync(cancellationToken);
}
