// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Application.Billing;

// Computes the deterministic lookup key for a recurring token (#3180d). The token is stored non-plaintext-
// comparable (redacted RecurringToken, at-rest encryption layered on later), so it cannot be matched by
// equality — this hash is what BillingPaymentMethod idempotency and the token-hash index key against.
// Not a security control (that is encryption); it only needs to be deterministic and collision-resistant
// for high-entropy provider tokens. A SEPARATE platform type from Payments' IProviderTokenHasher — the two
// billing contexts share no code path or credential.
public interface IBillingTokenHasher
{
    string Hash(string token);
}
