// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Integrations;
using Microsoft.AspNetCore.Components.Server.Circuits;

namespace FlowOS.Web.Booking;

/// <summary>
/// Whether a «Новини» switch starts on for this visitor (DEC-457 item 6): not in the EEA, the United Kingdom or Switzerland, and not when the country is unknown — the same
/// test as the ad switch. The country is read from the request and never stored.
/// </summary>
public sealed class NewsSwitchDefault(IHttpContextAccessor httpContextAccessor) : CircuitHandler
{
    private bool? _atCircuitStart;

    // A prerender has the request at hand; a circuit keeps the answer for the request that opened it.
    public bool On => _atCircuitStart ?? ForRequest(httpContextAccessor.HttpContext?.Request);

    public static bool ForRequest(HttpRequest? request) => AdCountry.IsCounted(AdCountry.Read(request));

    public override Task OnCircuitOpenedAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        _atCircuitStart = ForRequest(httpContextAccessor.HttpContext?.Request);
        return base.OnCircuitOpenedAsync(circuit, cancellationToken);
    }
}
