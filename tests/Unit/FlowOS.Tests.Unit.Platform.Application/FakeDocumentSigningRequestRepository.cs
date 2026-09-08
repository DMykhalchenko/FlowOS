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
}
