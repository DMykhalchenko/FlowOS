// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Net.Http.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Account;
using FlowOS.Web.FirstParty;

namespace FlowOS.ClientHttp;

// IInvitationClient over /api/me/invite/{token} (#14077). The person is the access token's, so they are not sent.
public sealed class HttpInvitationClient(HttpClient http) : IInvitationClient
{
    public Task<InvitationLanding> ReadAsync(string token, CancellationToken cancellationToken) =>
        AskAsync(HttpMethod.Get, PathOf(token), cancellationToken);

    public Task<InvitationLanding> AcceptAsync(string token, PlatformActorId person, CancellationToken cancellationToken) =>
        AskAsync(HttpMethod.Post, PathOf(token) + "/acceptance", cancellationToken);

    private static string PathOf(string token) => "/api/me/invite/" + Uri.EscapeDataString(token);

    private async Task<InvitationLanding> AskAsync(HttpMethod method, string path, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, path);
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound)
            return InvitationLanding.NotFound;
        if (!response.IsSuccessStatusCode)
        {
            return await FirstPartyErrors.ReadAsync(response, cancellationToken).ConfigureAwait(false) switch
            {
                FirstPartyApiException { Error: InvitationLookupsSpent.Error } => InvitationLanding.TooMany,
                FirstPartyApiException { Status: HttpStatusCode.Conflict, Error: var code } when DomainErrorLocalizer.IsDomainErrorCode(code) => throw new InvalidOperationException(code),
                var refused => throw refused,
            };
        }

        // The address is not named: it carries the token.
        return await response.Content.ReadFromJsonAsync<InvitationLanding>(FirstPartyJson.Options, cancellationToken).ConfigureAwait(false)
            ?? throw new HttpRequestException("The invitation was answered with nothing.");
    }
}
