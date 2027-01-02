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
        AskAsync<PlanOfferDto>(HttpMethod.Get, PathOf(space, planId), body: null, cancellationToken);

    public Task<PlanOfferDto?> BuyAtTheSpaceAsync(PlatformActorId actor, string space, Guid planId, CancellationToken cancellationToken) =>
        AskAsync<PlanOfferDto>(HttpMethod.Post, PathOf(space, planId) + "/purchase", body: null, cancellationToken);

    public Task<PlanCheckoutDto?> PayByCardAsync(PlatformActorId actor, string space, Guid planId, CancellationToken cancellationToken) =>
        AskAsync<PlanCheckoutDto>(HttpMethod.Post, PathOf(space, planId) + "/card", body: null, cancellationToken);

    public Task<PlanGiftDto?> BuyAsGiftAsync(PlatformActorId actor, string space, Guid planId, string recipientName, string? wish, CancellationToken cancellationToken) =>
        AskAsync<PlanGiftDto>(HttpMethod.Post, PathOf(space, planId) + "/gift", JsonContent.Create(new PlanGiftRequest(recipientName, wish), options: FirstPartyJson.Options), cancellationToken);

    public Task<PlanGiftDto?> GetGiftAsync(PlatformActorId actor, string space, Guid planId, Guid purchaseId, CancellationToken cancellationToken) =>
        AskAsync<PlanGiftDto>(HttpMethod.Get, PathOf(space, planId) + $"/gift/{purchaseId}", body: null, cancellationToken);

    private static string PathOf(string space, Guid planId) => $"/api/me/studios/{Uri.EscapeDataString(space)}/plans/{planId}";

    private async Task<T?> AskAsync<T>(HttpMethod method, string path, HttpContent? body, CancellationToken cancellationToken)
        where T : class
    {
        using var request = new HttpRequestMessage(method, path) { Content = body };
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound)
            return null;
        if (!response.IsSuccessStatusCode)
            throw await FirstPartyErrors.ReadAsync(response, cancellationToken).ConfigureAwait(false);

        return await response.Content.ReadFromJsonAsync<T>(FirstPartyJson.Options, cancellationToken).ConfigureAwait(false)
            ?? throw new HttpRequestException($"{path} answered with nothing.");
    }
}
