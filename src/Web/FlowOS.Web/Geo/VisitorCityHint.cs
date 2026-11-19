// SPDX-License-Identifier: Apache-2.0
using Microsoft.AspNetCore.Components.Server.Circuits;

namespace FlowOS.Web.Geo;

/// <summary>
/// #10923 (owner 19.11) — the city the proxy guessed from the visitor's IP, only ever the ORDER of the catalogue's city chips, never a filter. Cloudflare's managed transform «Add visitor location
/// headers» sends it as <c>CF-IPCity</c>; the transform is the owner's setting, so a missing header is the ordinary case and silently skips this source. Read from the request while it is reachable
/// (prerender) or captured once at circuit start (<see cref="VisitorCityCaptureHandler"/>) — a connected circuit has no <c>HttpContext</c>.
/// </summary>
public sealed class VisitorCityHint(IHttpContextAccessor httpContextAccessor)
{
    public const string HeaderName = "CF-IPCity";

    private string? _captured;

    public string? Value
    {
        get => _captured ?? Read(httpContextAccessor.HttpContext);
        set => _captured = value;
    }

    internal static string? Read(HttpContext? context) =>
        context is not null && context.Request.Headers.TryGetValue(HeaderName, out var header) && !string.IsNullOrWhiteSpace(header.ToString())
            ? header.ToString().Trim()
            : null;
}

public sealed class VisitorCityCaptureHandler(IHttpContextAccessor httpContextAccessor, VisitorCityHint hint) : CircuitHandler
{
    public override Task OnCircuitOpenedAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        hint.Value = VisitorCityHint.Read(httpContextAccessor.HttpContext);
        return base.OnCircuitOpenedAsync(circuit, cancellationToken);
    }
}
