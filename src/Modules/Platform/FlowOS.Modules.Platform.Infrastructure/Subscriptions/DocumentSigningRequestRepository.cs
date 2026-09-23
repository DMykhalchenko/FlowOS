// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Platform.Infrastructure.Subscriptions;

// Persistence for the qualified-signature workflow aggregate (#5356, #4507) over the shared PlatformDbContext.
public sealed class DocumentSigningRequestRepository : IDocumentSigningRequestRepository
{
    private readonly PlatformDbContext _db;

    public DocumentSigningRequestRepository(PlatformDbContext db) => _db = db;

    public Task<DocumentSigningRequest?> FindByIdAsync(DocumentSigningRequestId id, CancellationToken cancellationToken)
        => _db.DocumentSigningRequests.FirstOrDefaultAsync(r => r.Id == id, cancellationToken);

    public Task AddAsync(DocumentSigningRequest request, CancellationToken cancellationToken)
    {
        _db.DocumentSigningRequests.Add(request);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
        => _db.SaveChangesAsync(cancellationToken);

    public async Task<IReadOnlyList<DocumentSigningRequest>> ListBySubscriptionIdAsync(
        SubscriptionId subscriptionId, int limit, CancellationToken cancellationToken)
        => await _db.DocumentSigningRequests
            .Where(r => r.SubscriptionId == subscriptionId)
            .OrderByDescending(r => r.RequestedAt)
            .Take(limit)
            .ToListAsync(cancellationToken)
            .ConfigureAwait(false);

    public Task<DocumentSigningRequest?> FindByInvoiceIdAsync(
        SubscriptionInvoiceId invoiceId, CancellationToken cancellationToken)
        => _db.DocumentSigningRequests.FirstOrDefaultAsync(r => r.InvoiceId == invoiceId, cancellationToken);

    public Task<DocumentSigningRequest?> FindOpenLicenceContractRequestAsync(
        SubscriptionId subscriptionId, CancellationToken cancellationToken)
        => _db.DocumentSigningRequests.FirstOrDefaultAsync(
            r => r.SubscriptionId == subscriptionId
                && r.Kind == DocumentKind.LicenceContract
                && r.Status != SigningStatus.Signed
                && r.Status != SigningStatus.Expired
                && r.Status != SigningStatus.Cancelled,
            cancellationToken);
}
