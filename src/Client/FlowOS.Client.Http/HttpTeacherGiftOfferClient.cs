// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Net.Http.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Web.FirstParty;
using FlowOS.Web.Memberships;

namespace FlowOS.ClientHttp;

// ITeacherGiftOfferClient over /api/me/catalogue/teachers/{slug}/plans/{planId}/gift (#14051). The person is the token's, so neither the viewer nor the buyer is sent.
public sealed class HttpTeacherGiftOfferClient(HttpClient http) : ITeacherGiftOfferClient
{
    public Task<TeacherGiftOffer?> GetAsync(string teacher, Guid planId, PlatformActorId? viewer, Guid? order, CancellationToken cancellationToken) =>
        AskAsync<TeacherGiftOffer>(HttpMethod.Get, order is { } placed ? PathOf(teacher, planId, placed) : PathOf(teacher, planId), body: null, cancellationToken);

    public Task<TeacherGiftOrderDto?> OrderAsync(
        string teacher, Guid planId, PlatformActorId buyer, Guid order, string? recipientName, string? wish, CancellationToken cancellationToken) =>
        AskAsync<TeacherGiftOrderDto>(HttpMethod.Put, PathOf(teacher, planId, order), JsonContent.Create(new PlanGiftRequest(recipientName, wish), options: FirstPartyJson.Options), cancellationToken);

    private static string PathOf(string teacher, Guid planId) => $"/api/me/catalogue/teachers/{Uri.EscapeDataString(teacher)}/plans/{planId}/gift";

    private static string PathOf(string teacher, Guid planId, Guid order) => $"{PathOf(teacher, planId)}/{order}";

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
            ?? throw new HttpRequestException("The gift of a teacher's plan was answered with nothing.");
    }
}
