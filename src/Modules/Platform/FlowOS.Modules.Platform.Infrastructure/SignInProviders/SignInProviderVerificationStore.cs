// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.SignInProviders;
using FlowOS.Modules.Platform.Domain.SignInProviders;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Platform.Infrastructure.SignInProviders;

// Resolves the same scoped PlatformDbContext the operator audit trail stages into, on purpose: the handler
// changes the flag, stages its audit entry, and this SaveChangesAsync commits both in ONE transaction (ADR-0022 §1).
internal sealed class SignInProviderVerificationStore : ISignInProviderVerificationStore
{
    private readonly PlatformDbContext _db;

    public SignInProviderVerificationStore(PlatformDbContext db) => _db = db;

    public Task<SignInProviderVerification?> FindAsync(SignInProviderKind provider, CancellationToken cancellationToken) =>
        _db.SignInProviderVerifications.FirstOrDefaultAsync(v => v.Provider == provider, cancellationToken);

    public void Add(SignInProviderVerification verification) => _db.SignInProviderVerifications.Add(verification);

    public async Task<IReadOnlySet<SignInProviderKind>> VerifiedAsync(CancellationToken cancellationToken)
    {
        var rows = await _db.SignInProviderVerifications
            .AsNoTracking()
            .OrderBy(v => v.Provider)
            .Select(v => new { v.Provider, v.IsVerified })
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

        // A provider with a row means what its row says; one without means its default.
        var verified = Enum.GetValues<SignInProviderKind>().Where(SignInProviderDefaults.VerifiedWithoutRow).ToHashSet();
        foreach (var row in rows)
        {
            if (row.IsVerified)
                verified.Add(row.Provider);
            else
                verified.Remove(row.Provider);
        }

        return verified;
    }

    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        // A lost version race, or a first row another request inserted between this one's read and write: «someone else changed it».
        catch (Exception ex) when (ex is DbUpdateConcurrencyException || ex is DbUpdateException { InnerException: Npgsql.PostgresException { SqlState: Npgsql.PostgresErrorCodes.UniqueViolation } })
        {
            throw new InvalidOperationException(SignInProviderErrors.ConcurrentChange, ex);
        }
    }
}
