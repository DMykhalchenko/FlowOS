// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Application.Billing;

// Verifies a platform-billing webhook's signature against the platform's OWN merchant private key (#3180d).
// A port, not the crypto itself: the private key is an infrastructure secret (PlatformBillingOptions), so
// the reconcile handler — which must reject a forged callback BEFORE any state mutation — depends on this
// seam and never on the key. Separate from the client→studio Payments signature service by design.
public interface IBillingSignatureVerifier
{
    bool Verify(string data, string signature);
}
