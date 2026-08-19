// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.Modules.Payments.Application.Queries;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace FlowOS.Modules.Payments.Infrastructure.Monobank;

public sealed class MonobankApiClient : IMonobankApiClient
{
    private readonly HttpClient _http;

    public MonobankApiClient(HttpClient http) => _http = http;

    public async Task<(string InvoiceId, string PageUrl)> CreateInvoiceAsync(
        long amountKopecks, string description, string orderId,
        string webHookUrl, string redirectUrl, string merchantToken,
        bool saveCard, string? walletId, CancellationToken cancellationToken)
    {
        var payload = new
        {
            amount = amountKopecks,
            ccy = 980, // UAH ISO 4217 numeric
            merchantPaymInfo = new
            {
                reference = orderId,
                destination = description,
            },
            redirectUrl,
            webHookUrl,
            validity = 3600,
            paymentType = "debit",
            saveCardData = saveCard ? new { saveCard = true, walletId } : null,
        };

        using var request = new HttpRequestMessage(HttpMethod.Post, "https://api.monobank.ua/api/merchant/invoice/create")
        {
            Content = JsonContent.Create(payload, options: new JsonSerializerOptions
            {
                PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
                DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
            })
        };
        request.Headers.Add("X-Token", merchantToken);

        var response = await _http.SendAsync(request, cancellationToken).ConfigureAwait(false);

        if (!response.IsSuccessStatusCode)
        {
            var err = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            throw new InvalidOperationException($"{DomainErrorCodes.Payment.MonobankInvoiceCreateFailed}: {err}");
        }

        var result = await response.Content.ReadFromJsonAsync<InvoiceCreateResponse>(cancellationToken).ConfigureAwait(false);
        if (result?.InvoiceId is null || result.PageUrl is null)
            throw new InvalidOperationException(DomainErrorCodes.Payment.MonobankInvoiceCreateFailed);

        return (result.InvoiceId, result.PageUrl);
    }

    private sealed record InvoiceCreateResponse(
        [property: JsonPropertyName("invoiceId")] string? InvoiceId,
        [property: JsonPropertyName("pageUrl")] string? PageUrl);
}
