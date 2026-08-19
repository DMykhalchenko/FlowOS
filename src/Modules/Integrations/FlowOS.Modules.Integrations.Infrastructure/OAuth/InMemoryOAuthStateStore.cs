// SPDX-License-Identifier: Apache-2.0
using System.Collections.Concurrent;
using FlowOS.Modules.Integrations.Application.Queries;
using FlowOS.Modules.Integrations.Domain.OAuth;

namespace FlowOS.Modules.Integrations.Infrastructure.OAuth;

public sealed class InMemoryOAuthStateStore : IOAuthStateStore
{
    private readonly ConcurrentDictionary<string, OAuthState> _states = new();

    public Task StoreAsync(OAuthState state, CancellationToken cancellationToken)
    {
        _states[state.Value] = state;
        return Task.CompletedTask;
    }

    public Task<OAuthState?> ConsumeAsync(string stateValue, CancellationToken cancellationToken)
    {
        _states.TryRemove(stateValue, out var state);
        return Task.FromResult(state);
    }
}
