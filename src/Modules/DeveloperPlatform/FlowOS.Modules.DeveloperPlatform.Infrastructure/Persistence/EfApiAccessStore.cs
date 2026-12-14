// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.DeveloperPlatform.Application.Access;
using FlowOS.Modules.DeveloperPlatform.Domain.Access;
using FlowOS.Modules.DeveloperPlatform.Domain.Installations;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace FlowOS.Modules.DeveloperPlatform.Infrastructure.Persistence;

internal sealed class EfApiAccessStore(DeveloperPlatformDbContext db) : IApiAccessStore
{
    public Task<AuthorizationCode?> FindCodeAsync(string hash, CancellationToken cancellationToken) =>
        db.AuthorizationCodes.FirstOrDefaultAsync(c => c.Hash == hash, cancellationToken);

    public Task<ApiToken?> FindTokenAsync(string hash, CancellationToken cancellationToken) =>
        db.ApiTokens.FirstOrDefaultAsync(t => t.Hash == hash, cancellationToken);

    public void Add(ApiToken token) => db.ApiTokens.Add(token);

    public void Add(AuthorizationCode code) => db.AuthorizationCodes.Add(code);

    public async Task RemoveFamilyAsync(Guid familyId, CancellationToken cancellationToken) =>
        db.ApiTokens.RemoveRange(await db.ApiTokens.Where(t => t.FamilyId == familyId)
            .OrderBy(t => t.ExpiresAt).ToListAsync(cancellationToken).ConfigureAwait(false));

    public async Task RemoveExpiredAsync(AppInstallationId installationId, DateTimeOffset now, CancellationToken cancellationToken) =>
        db.ApiTokens.RemoveRange(await db.ApiTokens.Where(t => t.InstallationId == installationId && t.ExpiresAt <= now)
            .OrderBy(t => t.ExpiresAt).ToListAsync(cancellationToken).ConfigureAwait(false));

    public async Task<bool> TrySaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
            return true;
        }
        catch (DbUpdateConcurrencyException conflict)
        {
            // Reloaded so that a caller who must win (the family removal) can look again and retry.
            foreach (var entry in conflict.Entries)
                await entry.ReloadAsync(cancellationToken).ConfigureAwait(false);
            return false;
        }
        catch (DbUpdateException ex) when (ex.InnerException is PostgresException { SqlState: PostgresErrorCodes.UniqueViolation })
        {
            // Two consents for one studio and app at once: the second one installs nothing.
            return false;
        }
    }
}
