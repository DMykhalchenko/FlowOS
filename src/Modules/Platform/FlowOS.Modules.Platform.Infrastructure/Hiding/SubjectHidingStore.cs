// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Hiding;
using FlowOS.Modules.Platform.Domain.Hiding;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Platform.Infrastructure.Hiding;

// Resolves the same scoped PlatformDbContext the operator audit trail stages into, on purpose: the handler
// changes the hiding row, stages its audit entry, and this SaveChangesAsync commits both — and the outbox
// event the interceptor drains — in ONE transaction (ADR-0022 §1, ADR-0015).
internal sealed class SubjectHidingStore : ISubjectHidingStore
{
    private readonly PlatformDbContext _db;

    public SubjectHidingStore(PlatformDbContext db) => _db = db;

    public Task<SubjectHiding?> FindAsync(PlatformActorId actorId, CancellationToken cancellationToken) =>
        _db.SubjectHidings.FirstOrDefaultAsync(h => h.ActorId == actorId, cancellationToken);

    public void Add(SubjectHiding hiding) => _db.SubjectHidings.Add(hiding);

    public async Task<IReadOnlySet<Guid>> CatalogueHiddenAmongAsync(
        IReadOnlyCollection<Guid> actorIds, CancellationToken cancellationToken)
    {
        if (actorIds.Count == 0)
            return new HashSet<Guid>();

        var wanted = actorIds.Select(PlatformActorId.From).ToList();
        var hidden = await _db.SubjectHidings
            .AsNoTracking()
            .Where(h => wanted.Contains(h.ActorId) && h.CatalogueHiddenAtUtc != null)
            .Select(h => h.ActorId)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);
        return hidden.Select(id => id.Value).ToHashSet();
    }

    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        // A lost version race, or a first row another request inserted between this one's read and write. Both
        // mean «someone else changed this person», which the page can say; any other failure stays itself.
        catch (Exception ex) when (ex is DbUpdateConcurrencyException || IsUniqueViolation(ex))
        {
            throw new InvalidOperationException(HidingErrors.ConcurrentChange, ex);
        }
    }

    private static bool IsUniqueViolation(Exception ex) =>
        ex is DbUpdateException { InnerException: Npgsql.PostgresException { SqlState: Npgsql.PostgresErrorCodes.UniqueViolation } };
}
