// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Domain.ValueObjects;
using Microsoft.Extensions.Options;

namespace FlowOS.Web.Analytics;

/// <summary>
/// #11962 — the analytics visitor an online checkout keeps on its payment attempt, so the completed payment can be counted from the
/// server. Only for a payer who granted analytics consent and only when the server can send at all (<see cref="Ga4Options.IsConfigured"/>):
/// otherwise null and nothing is stored. Read from the request while it is reachable (prerender) or captured once when the circuit
/// opens (<see cref="CheckoutConversionVisitorCaptureHandler"/>) — a connected circuit has no <c>HttpContext</c>, and the checkout
/// click runs there. On a very first visit the `_ga` cookie may arrive after the circuit opened; that checkout is not counted.
/// </summary>
public sealed class CheckoutConversionVisitor(IHttpContextAccessor httpContextAccessor, IOptions<Ga4Options> options)
{
    private ConversionVisitor? _captured;
    private bool _wasCaptured;

    public ConversionVisitor? Value => _wasCaptured ? _captured : Read(httpContextAccessor.HttpContext);

    internal void Capture(HttpContext? context)
    {
        _captured = Read(context);
        _wasCaptured = true;
    }

    private ConversionVisitor? Read(HttpContext? context)
    {
        var o = options.Value;
        if (context is null || !o.IsConfigured)
            return null;
        return Ga4Visitor.Read(context.Request.Cookies, o.MeasurementId) is { } visitor
            ? new ConversionVisitor(visitor.ClientId, visitor.SessionId, visitor.AdConsent)
            : null;
    }
}
