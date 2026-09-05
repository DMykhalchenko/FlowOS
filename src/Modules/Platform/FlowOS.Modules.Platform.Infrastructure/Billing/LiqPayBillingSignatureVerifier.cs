// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Billing;
using Microsoft.Extensions.Options;

namespace FlowOS.Modules.Platform.Infrastructure.Billing;

// Verifies a platform-billing webhook against the platform's OWN LiqPay private key (#3180d) using the
// same base64(SHA1(key + data + key)) algorithm the provider signs with (LiqPayBillingSignature). The key
// is the single platform merchant credential (PlatformBillingOptions), never a per-tenant one — kept here
// in infrastructure so the Application reconcile handler depends only on the IBillingSignatureVerifier port.
public sealed class LiqPayBillingSignatureVerifier : IBillingSignatureVerifier
{
    private readonly PlatformBillingOptions _options;

    public LiqPayBillingSignatureVerifier(IOptions<PlatformBillingOptions> options) => _options = options.Value;

    // No I/O of its own: the shared secret is already bound. Completed-task rather than async/await so the
    // hot path allocates no state machine for a computation that never yields.
    public Task<bool> VerifyAsync(string data, string signature, CancellationToken cancellationToken)
        => Task.FromResult(LiqPayBillingSignature.Verify(data, signature, _options.LiqPayPrivateKey));
}
