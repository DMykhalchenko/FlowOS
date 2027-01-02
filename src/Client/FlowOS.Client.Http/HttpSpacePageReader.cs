// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Net.Http.Json;
using System.Net;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.FirstParty;
using FlowOS.Web.Public;
using FlowOS.Web.Scheduling;

namespace FlowOS.ClientHttp;

// The page of a space over /api/me/catalogue/spaces/{slug} (#13999). The viewer is the token's person, so the id is not sent.
public sealed class HttpSpacePageReader(HttpClient http) : ISpacePageReader, ISpaceRequestSender
{
    public async Task<SpacePage?> ReadAsync(string slug, PlatformActorId viewer, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(HttpMethod.Get, Path(slug), null, cancellationToken).ConfigureAwait(false);
        return response.StatusCode == HttpStatusCode.NotFound
            ? null
            : await response.Content.ReadFromJsonAsync<SpacePage>(FirstPartyJson.Options, cancellationToken).ConfigureAwait(false)
                ?? throw new HttpRequestException("The page of the space answered with nothing.");
    }

    public async Task<bool> SetFavoriteAsync(string slug, PlatformActorId viewer, bool favorite, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(HttpMethod.Put, Path(slug) + "/favorite", new { favorite }, cancellationToken).ConfigureAwait(false);
        return response.StatusCode != HttpStatusCode.NotFound;
    }

    public async Task<bool> SendAsync(string slug, PlatformActorId student, SpaceRequestDraft draft, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(HttpMethod.Post, Path(slug) + "/propose", draft, cancellationToken).ConfigureAwait(false);
        return response.StatusCode != HttpStatusCode.NotFound;
    }

    private static string Path(string slug) => $"/api/me/catalogue/spaces/{Uri.EscapeDataString(slug)}";

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object? body, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.AcceptLanguage.ParseAdd(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);
        if (body is not null)
            request.Content = JsonContent.Create(body, body.GetType(), options: FirstPartyJson.Options);

        var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (response.IsSuccessStatusCode || response.StatusCode == HttpStatusCode.NotFound)
            return response;

        using (response)
        {
            // The page reads a refusal of the domain as the server throws it.
            throw await FirstPartyErrors.ReadAsync(response, cancellationToken).ConfigureAwait(false) switch
            {
                FirstPartyApiException { Status: HttpStatusCode.Conflict } e when DomainErrorLocalizer.IsDomainErrorCode(e.Error) => new InvalidOperationException(e.Error),
                var other => other,
            };
        }
    }
}
