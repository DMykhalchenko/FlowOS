// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Application.Security;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Infrastructure.LiqPay;

// #12366 — `action=status` for a charge. Signed like every LiqPay v3 request; the answer is read over TLS from LiqPay itself.
public sealed class LiqPayStatusClient : ILiqPayStatusClient
{
    private const string RequestUrl = "https://www.liqpay.ua/api/request";

    private readonly HttpClient _http;
    private readonly ILiqPaySignatureService _signature;
    private readonly IPaymentProviderCredentialResolver _credentials;

    public LiqPayStatusClient(HttpClient http, ILiqPaySignatureService signature, IPaymentProviderCredentialResolver credentials)
    {
        _http = http;
        _signature = signature;
        _credentials = credentials;
    }

    public async Task<string?> GetChargeStatusAsync(ConnectionOwner payee, string providerOrderRef, CancellationToken cancellationToken)
    {
        var credential = await _credentials.ResolveAsync(payee, PaymentProvider.LiqPay, cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(credential.PublicKey))
            throw new InvalidOperationException("payment.liqpay_public_key_missing");

        var data = _signature.EncodeData(new { version = 3, public_key = credential.PublicKey, action = "status", order_id = providerOrderRef });
        using var content = new FormUrlEncodedContent(new Dictionary<string, string>
        {
            ["data"] = data,
            ["signature"] = _signature.ComputeSignature(data, credential.PlaintextCredential),
        });

        try
        {
            using var response = await _http.PostAsync(RequestUrl, content, cancellationToken).ConfigureAwait(false);
            return response.IsSuccessStatusCode ? await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false) : null;
        }
        catch (Exception ex) when (ex is HttpRequestException || (ex is TaskCanceledException && !cancellationToken.IsCancellationRequested))
        {
            return null;
        }
    }
}
