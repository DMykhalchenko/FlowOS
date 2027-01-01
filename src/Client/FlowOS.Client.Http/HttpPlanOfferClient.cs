// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Net.Http.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.FirstParty;
using FlowOS.Web.Memberships;

namespace FlowOS.ClientHttp;

// IPlanOfferClient over /api/me/studios/{slug}/plans/{planId} (#14003). The person is the token's, so the actor is not sent.
public sealed class HttpPlanOfferClient(HttpClient http) : IPlanOfferClient
{
    public Task<PlanOfferDto?> GetAsync(PlatformActorId actor, string space, Guid planId, CancellationToken cancellationToken) =>
        AskAsync(HttpMethod.Get, PathOf(space, planId), cancellationToken);

    public Task<PlanOfferDto?> BuyAtTheSpaceAsync(PlatformActorId actor, string space, Guid planId, CancellationToken cancellationToken) =>
        AskAsync(HttpMethod.Post, PathOf(space, planId) + "/purchase", cancellationToken);

    private static string PathOf(string space, Guid planId) => $"/api/me/studios/{Uri.EscapeDataString(space)}/plans/{planId}";

    private async Task<PlanOfferDto?> AskAsync(HttpMethod method, string path, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, path);
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound)
            return null;
        if (!response.IsSuccessStatusCode)
            throw await FirstPartyErrors.ReadAsync(response, cancellationToken).ConfigureAwait(false);

        return await response.Content.ReadFromJsonAsync<PlanOfferDto>(FirstPartyJson.Options, cancellationToken).ConfigureAwait(false)
            ?? throw new HttpRequestException($"{path} answered with nothing.");
    }
}
