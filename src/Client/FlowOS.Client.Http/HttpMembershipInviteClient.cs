// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Net.Http.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.FirstParty;
using FlowOS.Web.Memberships;

namespace FlowOS.ClientHttp;

// IMembershipInviteClient over /api/me/m/{code} (#14072). The person is the token's, so the viewer is not sent.
public sealed class HttpMembershipInviteClient(HttpClient http) : IMembershipInviteClient
{
    public Task<MembershipInviteSheet> ReadAsync(string code, PlatformActorId? viewer, CancellationToken cancellationToken) =>
        AskAsync(HttpMethod.Get, PathOf(code), cancellationToken);

    public Task<MembershipInviteSheet> AcceptAsync(string code, PlatformActorId actor, CancellationToken cancellationToken) =>
        AskAsync(HttpMethod.Post, PathOf(code) + "/joining", cancellationToken);

    private static string PathOf(string code) => "/api/me/m/" + Uri.EscapeDataString(code);

    private async Task<MembershipInviteSheet> AskAsync(HttpMethod method, string path, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, path);
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound)
            return MembershipInviteSheet.Unknown;
        if (!response.IsSuccessStatusCode)
        {
            var refused = await FirstPartyErrors.ReadAsync(response, cancellationToken).ConfigureAwait(false);
            return refused is FirstPartyApiException { Error: GiftLookupsSpent.Error } ? MembershipInviteSheet.TooMany : throw refused;
        }

        // The address is not named: it carries the code.
        return await response.Content.ReadFromJsonAsync<MembershipInviteSheet>(FirstPartyJson.Options, cancellationToken).ConfigureAwait(false)
            ?? throw new HttpRequestException("The invitation was answered with nothing.");
    }
}
