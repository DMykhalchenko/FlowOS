// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Payments.Application.Queries;

/// <summary>
/// Provides the monobank merchant public key for ECDSA verification.
/// Implementations should cache the key and refresh from api.monobank.ua/api/merchant/pubkey.
/// </summary>
public interface IMonobankPublicKeyCache
{
    Task<string> GetPublicKeyAsync(CancellationToken cancellationToken);
    Task RefreshAsync(CancellationToken cancellationToken);
}
