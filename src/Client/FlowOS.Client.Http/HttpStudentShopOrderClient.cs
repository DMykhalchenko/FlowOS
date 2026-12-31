// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Net.Http.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.FirstParty;
using FlowOS.Web.Payments;

namespace FlowOS.ClientHttp;

// IStudentShopOrderClient over /api/me/orders (#13903). An order is paid on the web: the checkout ends in a page of the web, so the first-party API opens none.
public sealed class HttpStudentShopOrderClient(HttpClient http) : IStudentShopOrderClient
{
    public async Task<IReadOnlyList<StudentShopOrderDto>> GetWaitingAsync(PlatformActorId person, CancellationToken cancellationToken)
    {
        using var response = await http.GetAsync("/api/me/orders", cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            throw await FirstPartyErrors.ReadAsync(response, cancellationToken).ConfigureAwait(false);

        return await response.Content.ReadFromJsonAsync<List<StudentShopOrderDto>>(FirstPartyJson.Options, cancellationToken).ConfigureAwait(false) ?? [];
    }

    public Task<StudentShopCheckout> PayAsync(PlatformActorId person, Guid tenantId, Guid orderId, string baseUrl, CancellationToken cancellationToken) =>
        throw new NotSupportedException("The first-party API has no route that opens a checkout; the order is paid on the web.");

    public async Task<string?> CancelAsync(PlatformActorId person, Guid tenantId, Guid orderId, CancellationToken cancellationToken)
    {
        using var response = await http.DeleteAsync($"/api/me/orders/{orderId}?space={tenantId}", cancellationToken).ConfigureAwait(false);
        if (response.IsSuccessStatusCode)
            return null;
        if (response.StatusCode == HttpStatusCode.Conflict)
            return DomainErrorCodes.Shop.OrderNotCancellable;

        throw await FirstPartyErrors.ReadAsync(response, cancellationToken).ConfigureAwait(false);
    }
}
