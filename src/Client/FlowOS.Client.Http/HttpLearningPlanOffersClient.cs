// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Net.Http.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.FirstParty;
using FlowOS.Web.LearningPaths;

namespace FlowOS.ClientHttp;

// ILearningPlanOffersClient over /api/me/catalogue/{teachers|spaces}/{slug}/learning-plans (#14065). The person is the token's, so neither the viewer nor the student is sent.
public sealed class HttpLearningPlanOffersClient(HttpClient http) : ILearningPlanOffersClient
{
    public Task<IReadOnlyList<PublicPlanView>?> GetAsync(PlanPageKind page, string slug, PlatformActorId viewer, CancellationToken cancellationToken) =>
        AskAsync<IReadOnlyList<PublicPlanView>>(HttpMethod.Get, PathOf(page, slug), cancellationToken);

    public Task<StartedLearningPlan?> StartAsync(PlanPageKind page, string slug, Guid planId, PlatformActorId student, CancellationToken cancellationToken) =>
        AskAsync<StartedLearningPlan>(HttpMethod.Post, $"{PathOf(page, slug)}/{planId}/start", cancellationToken);

    private static string PathOf(PlanPageKind page, string slug) =>
        $"/api/me/catalogue/{(page == PlanPageKind.Space ? "spaces" : "teachers")}/{Uri.EscapeDataString(slug)}/learning-plans";

    private async Task<T?> AskAsync<T>(HttpMethod method, string path, CancellationToken cancellationToken)
        where T : class
    {
        using var request = new HttpRequestMessage(method, path);
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound)
            return null;
        if (!response.IsSuccessStatusCode)
            throw await FirstPartyErrors.ReadAsync(response, cancellationToken).ConfigureAwait(false);

        return await response.Content.ReadFromJsonAsync<T>(FirstPartyJson.Options, cancellationToken).ConfigureAwait(false)
            ?? throw new HttpRequestException($"{path} answered with nothing.");
    }
}
