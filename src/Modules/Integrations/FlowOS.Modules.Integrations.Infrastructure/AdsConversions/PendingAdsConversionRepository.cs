// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Infrastructure.Persistence;
using FlowOS.Modules.Integrations.Application.AdsConversions;
using FlowOS.Modules.Integrations.Domain.AdsConversions;
using FlowOS.Modules.Integrations.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Integrations.Infrastructure.AdsConversions;

public sealed class PendingAdsConversionRepository(IntegrationsDbContext db) : IPendingAdsConversionRepository
{
    public async Task RecordAsync(PendingAdsConversion conversion, CancellationToken cancellationToken)
    {
        db.Add(conversion);
        try
        {
            await db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        }
        catch (DbUpdateException ex) when (ex.IsUniqueViolation())
        {
            db.Entry(conversion).State = EntityState.Detached;
        }
    }

    public async Task<IReadOnlyList<PendingAdsConversion>> ListAsync(CancellationToken cancellationToken)
    {
        var spaces = await db.SpacePendingAdsConversions.AsNoTracking().OrderBy(c => c.RecordedAt).ThenBy(c => c.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
        var teachers = await db.TeacherPendingAdsConversions.AsNoTracking().OrderBy(c => c.RecordedAt).ThenBy(c => c.Id).ToListAsync(cancellationToken).ConfigureAwait(false);
        return [.. spaces.Concat<PendingAdsConversion>(teachers).OrderBy(c => c.RecordedAt)];
    }

    // By id and not through the change tracker: a row another pass or an erasure took first is already in the state asked for.
    public Task DeleteAsync(PendingAdsConversion conversion, CancellationToken cancellationToken) => conversion switch
    {
        SpacePendingAdsConversion => db.SpacePendingAdsConversions.Where(c => c.Id == conversion.Id).ExecuteDeleteAsync(cancellationToken),
        TeacherPendingAdsConversion => db.TeacherPendingAdsConversions.Where(c => c.Id == conversion.Id).ExecuteDeleteAsync(cancellationToken),
        _ => throw new ArgumentOutOfRangeException(nameof(conversion)),
    };

    public Task<bool> AnyForVisitorAsync(AdsRecipient recipient, Guid visitorKey, CancellationToken cancellationToken) => recipient switch
    {
        AdsRecipient.Space space => db.SpacePendingAdsConversions.AnyAsync(c => c.TenantId == space.TenantId && c.VisitorKey == visitorKey, cancellationToken),
        AdsRecipient.Teacher teacher => db.TeacherPendingAdsConversions.AnyAsync(c => c.ActorId == teacher.ActorId && c.VisitorKey == visitorKey, cancellationToken),
        _ => throw new ArgumentOutOfRangeException(nameof(recipient)),
    };

    public Task DeleteForVisitorAsync(AdsRecipient recipient, Guid visitorKey, CancellationToken cancellationToken) => recipient switch
    {
        AdsRecipient.Space space => db.SpacePendingAdsConversions.Where(c => c.TenantId == space.TenantId && c.VisitorKey == visitorKey).ExecuteDeleteAsync(cancellationToken),
        AdsRecipient.Teacher teacher => db.TeacherPendingAdsConversions.Where(c => c.ActorId == teacher.ActorId && c.VisitorKey == visitorKey).ExecuteDeleteAsync(cancellationToken),
        _ => throw new ArgumentOutOfRangeException(nameof(recipient)),
    };

    public Task DeleteAllForAsync(AdsRecipient recipient, CancellationToken cancellationToken) => recipient switch
    {
        AdsRecipient.Space space => db.SpacePendingAdsConversions.Where(c => c.TenantId == space.TenantId).ExecuteDeleteAsync(cancellationToken),
        AdsRecipient.Teacher teacher => db.TeacherPendingAdsConversions.Where(c => c.ActorId == teacher.ActorId).ExecuteDeleteAsync(cancellationToken),
        _ => throw new ArgumentOutOfRangeException(nameof(recipient)),
    };

    public async Task<int> DeleteRecordedBeforeAsync(DateTimeOffset moment, CancellationToken cancellationToken) =>
        await db.SpacePendingAdsConversions.Where(c => c.RecordedAt <= moment).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false)
        + await db.TeacherPendingAdsConversions.Where(c => c.RecordedAt <= moment).ExecuteDeleteAsync(cancellationToken).ConfigureAwait(false);
}
