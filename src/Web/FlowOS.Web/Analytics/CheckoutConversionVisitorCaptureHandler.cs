// SPDX-License-Identifier: Apache-2.0
using Microsoft.AspNetCore.Components.Server.Circuits;

namespace FlowOS.Web.Analytics;

/// <summary>#11962 — reads the checkout's analytics visitor once, when the circuit opens and the request is still reachable.</summary>
internal sealed class CheckoutConversionVisitorCaptureHandler(IHttpContextAccessor httpContextAccessor, CheckoutConversionVisitor visitor) : CircuitHandler
{
    public override Task OnCircuitOpenedAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        visitor.Capture(httpContextAccessor.HttpContext);
        return base.OnCircuitOpenedAsync(circuit, cancellationToken);
    }
}
