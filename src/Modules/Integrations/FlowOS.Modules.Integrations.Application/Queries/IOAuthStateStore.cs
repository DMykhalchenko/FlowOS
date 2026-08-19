// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Integrations.Domain.OAuth;

namespace FlowOS.Modules.Integrations.Application.Queries;

public interface IOAuthStateStore
{
    Task StoreAsync(OAuthState state, CancellationToken cancellationToken);
    Task<OAuthState?> ConsumeAsync(string stateValue, CancellationToken cancellationToken);
}
