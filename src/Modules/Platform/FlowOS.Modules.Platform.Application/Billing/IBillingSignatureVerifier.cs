// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Application.Billing;

// Verifies a platform-billing webhook's signature against the platform's OWN merchant private key (#3180d).
// A port, not the crypto itself: the private key is an infrastructure secret (PlatformBillingOptions), so
// the reconcile handler — which must reject a forged callback BEFORE any state mutation — depends on this
// seam and never on the key. Separate from the client→studio Payments signature service by design.
public interface IBillingSignatureVerifier
{
    // ASYNC because an acquirer's verification may need I/O, and one of ours does (#5162). LiqPay verifies
    // with a shared secret already in options — a pure computation, and this seam was synchronous for that
    // reason. Monobank instead verifies with the acquirer's PUBLIC key, fetched over HTTP, cached, and
    // re-fetched when a signature stops validating, because the provider rotates it and instructs callers
    // to re-request on failure. A synchronous seam leaves only blocking on that I/O inside a request path,
    // which trades a rejected forgery for a starved thread pool.
    //
    // So ADR-0020's "adding an acquirer is four classes plus one case, and touches no command" holds for an
    // acquirer shaped like LiqPay, and did not survive the second one. The widening is small — one call
    // site — but it belongs in the ADR's record rather than being discovered again.
    Task<bool> VerifyAsync(string data, string signature, CancellationToken cancellationToken);
}
