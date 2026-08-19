// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Payments.Application.Security;

/// <summary>
/// Computes a deterministic lookup key for a stored card's provider token. ProviderToken itself is
/// encrypted at rest (non-deterministic per encryption), so it cannot be matched by equality — this
/// hash is what SaveStoredPaymentMethodHandler's idempotency check and the DB's unique index key
/// against instead. Not a security control on its own (that's the encryption); this only needs to be
/// deterministic and collision-resistant for high-entropy, provider-issued token values.
/// </summary>
public interface IProviderTokenHasher
{
    string Hash(string token);
}
