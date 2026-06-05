using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.TrustLedger;

namespace FlowOS.Tests.Unit.Practitioner.Application;

internal sealed class FakeTrustLedgerRepository : ITrustLedgerRepository
{
    private readonly Dictionary<TrustLedgerId, TrustLedger> _store = [];
    public bool SaveChangesCalled { get; private set; }

    public Task<TrustLedger?> FindAsync(TrustLedgerId id, CancellationToken cancellationToken)
    {
        _store.TryGetValue(id, out var ledger);
        return Task.FromResult(ledger);
    }

    public Task<TrustLedger?> FindByActorAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var ledger = _store.Values.FirstOrDefault(l => l.ActorId == actorId);
        return Task.FromResult(ledger);
    }

    public Task AddAsync(TrustLedger ledger, CancellationToken cancellationToken)
    {
        _store[ledger.Id] = ledger;
        return Task.CompletedTask;
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        SaveChangesCalled = true;
        return Task.CompletedTask;
    }
}
