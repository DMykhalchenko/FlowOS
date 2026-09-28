// SPDX-License-Identifier: Apache-2.0
using System.Text;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Infrastructure.Registry;
using Microsoft.Extensions.Configuration;

namespace FlowOS.Modules.Payments.Infrastructure.Monobank;

/// <summary>
/// #6407 — monobank's Tap-to-Phone deeplink contract, read 2026-09-27 from the t2p-android / t2p-ios docs:
/// <c>https://terminal.mono.bank/payment/start?id&amp;integratorId&amp;terminal&amp;amount&amp;purpose&amp;callbackSuccess&amp;callbackFail[&amp;deeplinkCallback]</c>.
/// Every value is URL-encoded (the docs require it for the URLs; the purpose is free text). <c>paymentFlow</c> is
/// left to its default (nfc). <c>paymentType</c> defaults to <c>purchase</c> — #6425 adds the one other value this
/// integration builds, <c>refund</c>, carrying the original charge's <c>rrn</c> (<see cref="MonobankTerminalDeeplink.Rrn"/>).
/// </summary>
public sealed class MonobankTerminalDeeplinkBuilder : IMonobankTerminalDeeplinkBuilder
{
    public const string StartUrl = "https://terminal.mono.bank/payment/start";
    public const int MaxPurposeLength = 250;
    public const int MaxIdLength = 250;

    private readonly string? _integratorId;

    public MonobankTerminalDeeplinkBuilder(IConfiguration configuration)
    {
        var configured = configuration[StaticPaymentFeatureFlags.MonobankTerminalIntegratorIdKey];
        _integratorId = string.IsNullOrWhiteSpace(configured) ? null : configured.Trim();
    }

    public bool IsConfigured => _integratorId is not null;

    public string Build(MonobankTerminalDeeplink request)
    {
        if (_integratorId is null)
            throw new InvalidOperationException(DomainErrorCodes.Payment.TerminalIntegratorNotConfigured);

        ArgumentException.ThrowIfNullOrWhiteSpace(request.ExternalPaymentId);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.TerminalId);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.CallbackUrl);
        if (request.ExternalPaymentId.Length > MaxIdLength)
            throw new ArgumentException("monobank caps the payment id at 250 characters.", nameof(request));
        if (request.AmountKopecks <= 0)
            throw new InvalidOperationException("payment.amount_invalid");

        var purpose = request.Purpose.Trim();
        // Cut on a char boundary that does not split a surrogate pair (an emoji in a class name), which would
        // leave an unpaired surrogate that UTF-8 escaping cannot represent.
        if (purpose.Length > MaxPurposeLength)
            purpose = purpose[..(char.IsHighSurrogate(purpose[MaxPurposeLength - 1]) ? MaxPurposeLength - 1 : MaxPurposeLength)];

        if (request.Rrn is { Length: 0 })
            throw new ArgumentException("A refund deeplink's rrn must not be blank.", nameof(request));

        var url = new StringBuilder(StartUrl)
            .Append("?id=").Append(Uri.EscapeDataString(request.ExternalPaymentId))
            .Append("&integratorId=").Append(Uri.EscapeDataString(_integratorId))
            .Append("&terminal=").Append(Uri.EscapeDataString(request.TerminalId))
            .Append("&amount=").Append(request.AmountKopecks)
            .Append("&purpose=").Append(Uri.EscapeDataString(purpose))
            .Append("&callbackSuccess=").Append(Uri.EscapeDataString(request.CallbackUrl))
            .Append("&callbackFail=").Append(Uri.EscapeDataString(request.CallbackUrl));

        if (request.Rrn is { Length: > 0 } rrn)
            url.Append("&paymentType=refund&rrn=").Append(Uri.EscapeDataString(rrn));

        if (!string.IsNullOrWhiteSpace(request.ReturnUrl))
            url.Append("&deeplinkCallback=").Append(Uri.EscapeDataString(request.ReturnUrl));

        return url.ToString();
    }
}
