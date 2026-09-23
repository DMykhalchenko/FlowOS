// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;

namespace FlowOS.Tests.Unit.Platform.Application;

internal sealed class FakeDocumentSigningRequestRepository : IDocumentSigningRequestRepository
{
    private readonly List<DocumentSigningRequest> _stored = [];

    public int SaveCount { get; private set; }

    public FakeDocumentSigningRequestRepository(params DocumentSigningRequest[] seeded) => _stored.AddRange(seeded);

    public Task<DocumentSigningRequest?> FindByIdAsync(DocumentSigningRequestId id, CancellationToken cancellationToken)
        => Task.FromResult(_stored.FirstOrDefault(r => r.Id == id));

    public Task AddAsync(DocumentSigningRequest request, CancellationToken cancellationToken)
    {
        _stored.Add(request);
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        SaveCount++;
        return Task.CompletedTask;
    }

    public Task<IReadOnlyList<DocumentSigningRequest>> ListBySubscriptionIdAsync(
        SubscriptionId subscriptionId, int limit, CancellationToken cancellationToken)
        => Task.FromResult<IReadOnlyList<DocumentSigningRequest>>(
            [.. _stored.Where(r => r.SubscriptionId == subscriptionId).OrderByDescending(r => r.RequestedAt).Take(limit)]);

    public Task<DocumentSigningRequest?> FindByInvoiceIdAsync(SubscriptionInvoiceId invoiceId, CancellationToken cancellationToken)
        => Task.FromResult(_stored.FirstOrDefault(r => r.InvoiceId == invoiceId));

    public Task<DocumentSigningRequest?> FindOpenLicenceContractRequestAsync(
        SubscriptionId subscriptionId, CancellationToken cancellationToken)
        => Task.FromResult(_stored.FirstOrDefault(r =>
            r.SubscriptionId == subscriptionId
            && r.Kind == DocumentKind.LicenceContract
            && r.Status is not (SigningStatus.Signed or SigningStatus.Expired or SigningStatus.Cancelled)));
}
