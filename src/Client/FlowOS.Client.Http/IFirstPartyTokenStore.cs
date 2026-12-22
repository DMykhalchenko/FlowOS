// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Client.Http;

// Where the host keeps the tokens: SecureStorage in the shell (net11 3.6). The handler is the only caller, so a host implements three methods and nothing else.
public interface IFirstPartyTokenStore
{
    Task<FirstPartyTokens?> ReadAsync(CancellationToken cancellationToken);

    Task WriteAsync(FirstPartyTokens tokens, CancellationToken cancellationToken);

    Task ClearAsync(CancellationToken cancellationToken);
}
