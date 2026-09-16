// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Integrations.Application.Queries;
using FlowOS.Modules.Integrations.Domain.OAuth;
using FlowOS.Modules.Integrations.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace FlowOS.Modules.Integrations.Infrastructure.OAuth;

// #3173 — replaces InMemoryOAuthStateStore (#3026: survived neither a restart mid-flow nor a second
// replica). EF-backed against the same IntegrationsDbContext every other repository in this module uses,
// scoped per-request like them — a connect flow's start and callback are two separate HTTP requests
// (and, on a multi-replica deployment, potentially two separate processes), so nothing but a shared,
// durable store can hand the callback back what the start leg wrote.
public sealed class PersistedOAuthStateStore : IOAuthStateStore
{
    private readonly IntegrationsDbContext _db;

    public PersistedOAuthStateStore(IntegrationsDbContext db) => _db = db;

    public async Task StoreAsync(OAuthState state, CancellationToken cancellationToken)
    {
        _db.OAuthStates.Add(new OAuthStateRecord(state.Value, state.ExpiresAt));
        await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<OAuthState?> ConsumeAsync(string stateValue, CancellationToken cancellationToken)
    {
        var record = await _db.OAuthStates.FirstOrDefaultAsync(s => s.Value == stateValue, cancellationToken).ConfigureAwait(false);
        if (record is null)
            return null;

        // Consumed once, successfully or not — a state that failed validation (e.g. expired) must not be
        // retryable by resubmitting the same callback URL, matching the old in-memory store's TryRemove
        // semantics (removal happened unconditionally, before the expiry check).
        _db.OAuthStates.Remove(record);
        await _db.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return new OAuthState(record.Value, record.ExpiresAt);
    }
}
