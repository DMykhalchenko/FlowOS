// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Net.Http.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.FirstParty;
using FlowOS.Web.Settings;
using FlowOS.Web.Student;

namespace FlowOS.ClientHttp;

// «Безпека» over /api/me/security (#13952). The person is the token's, so the id is not sent.
public sealed class HttpMySecurityClient(HttpClient http) : IMySecurityClient
{
    private const string Address = "/api/me/security";

    public Task<MySecurity> GetAsync(PlatformActorId actor, CancellationToken cancellationToken) =>
        AskAsync<MySecurity>(HttpMethod.Get, Address, null, cancellationToken);

    public Task<ContactSharingDto> ShareAsync(PlatformActorId actor, TeacherContactDisclosureKind channel, ContactAudience audience, bool shared, CancellationToken cancellationToken) =>
        AskAsync<ContactSharingDto>(HttpMethod.Put, Address + "/sharing", JsonContent.Create(new { channel, audience, shared }, options: FirstPartyJson.Options), cancellationToken);

    private async Task<T> AskAsync<T>(HttpMethod method, string address, HttpContent? body, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, address) { Content = body };
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            // The page reads a refusal of the domain as the server throws it.
            throw await FirstPartyErrors.ReadAsync(response, cancellationToken).ConfigureAwait(false) switch
            {
                FirstPartyApiException { Status: HttpStatusCode.Conflict } e when DomainErrorLocalizer.IsDomainErrorCode(e.Error) => new InvalidOperationException(e.Error),
                var other => other,
            };
        }

        return await response.Content.ReadFromJsonAsync<T>(FirstPartyJson.Options, cancellationToken).ConfigureAwait(false)
            ?? throw new HttpRequestException($"{address} answered with nothing.");
    }
}
