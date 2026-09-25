// SPDX-License-Identifier: Apache-2.0
using Microsoft.AspNetCore.Components.Server.Circuits;

namespace FlowOS.Web.Booking;

/// <summary>
/// #6246 — captures the connecting client's IP into <see cref="PublicBookingCircuitClientIp"/> while
/// <c>HttpContext</c> is still reachable, per the documented Blazor Server "capture state at circuit
/// start" pattern (<c>OnCircuitOpenedAsync</c> runs as part of the negotiate/connect request, unlike any
/// later circuit event). Registered for every circuit rather than gated to <c>BookingPage</c> specifically
/// — <c>CircuitHandler</c> has no per-page registration — but the work is one header/property read, so
/// paying it on every circuit costs nothing worth branching on.
/// </summary>
public sealed class PublicBookingCircuitIpCaptureHandler(
    IHttpContextAccessor httpContextAccessor, PublicBookingCircuitClientIp circuitClientIp) : CircuitHandler
{
    public override Task OnCircuitOpenedAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        if (httpContextAccessor.HttpContext is { } ctx)
            circuitClientIp.Value = FlowOS.Web.Security.SecurityExtensions.ResolveClientIp(ctx);

        return base.OnCircuitOpenedAsync(circuit, cancellationToken);
    }
}
