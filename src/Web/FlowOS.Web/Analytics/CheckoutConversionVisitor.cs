// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Subscriptions;
using Microsoft.Extensions.Options;

namespace FlowOS.Web.Analytics;

/// <summary>
/// #12756 — the analytics visitor a FlowOS subscription checkout keeps until it is paid, so the sale can be counted from the server.
/// Only the platform's own sales: a payment to a space or a teacher is never counted (#12752). Only with analytics consent and a server
/// able to send. Captured when the circuit opens (<see cref="CheckoutConversionVisitorCaptureHandler"/>): the checkout click has no
/// <c>HttpContext</c>.
/// </summary>
public sealed class CheckoutConversionVisitor(IHttpContextAccessor httpContextAccessor, IOptions<Ga4Options> options)
{
    private CheckoutVisitor? _captured;
    private bool _wasCaptured;

    public CheckoutVisitor? Value => _wasCaptured ? _captured : Read(httpContextAccessor.HttpContext);

    internal void Capture(HttpContext? context)
    {
        _captured = Read(context);
        _wasCaptured = true;
    }

    private CheckoutVisitor? Read(HttpContext? context)
    {
        var o = options.Value;
        if (context is null || !o.IsConfigured)
            return null;
        return Ga4Visitor.Read(context.Request.Cookies, o.MeasurementId) is { } visitor
            ? new CheckoutVisitor(visitor.ClientId, visitor.SessionId, visitor.AdConsent)
            : null;
    }
}
