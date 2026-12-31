// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Net.Http.Json;
using System.Security.Claims;
using FlowOS.Web.Feed;
using FlowOS.Web.FirstParty;

namespace FlowOS.ClientHttp;

// «Меню» and its search over /api/me/menu (#13900). The person is the token's, so the principal is not sent. The words come from the server, so a request names the language the interface is in.
public sealed class HttpMenuClient(HttpClient http) : IMenuReader, IMenuSearch
{
    public async Task<PersonMenu> ReadAsync(ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        var menu = await AskAsync<PersonMenu>(HttpMethod.Get, "/api/me/menu", null, cancellationToken).ConfigureAwait(false);
        // The logo is the key of a file of the server, and the sheet that shows it here is not the server's.
        return menu.Space is { LogoRef: { Length: > 0 } logo } space && http.BaseAddress is { } host
            ? menu with { Space = space with { LogoRef = new Uri(host, $"/media/{logo}").AbsoluteUri } }
            : menu;
    }

    public Task<IReadOnlyList<MenuSearchCell>> GetCellsAsync(ClaimsPrincipal user, CancellationToken cancellationToken) =>
        AskAsync<IReadOnlyList<MenuSearchCell>>(HttpMethod.Get, "/api/me/menu/cells", null, cancellationToken);

    public Task<IReadOnlyList<MenuSearchHit>> SearchAsync(ClaimsPrincipal user, string query, CancellationToken cancellationToken) =>
        AskAsync<IReadOnlyList<MenuSearchHit>>(HttpMethod.Post, "/api/me/menu/search", new { query }, cancellationToken);

    private async Task<T> AskAsync<T>(HttpMethod method, string path, object? body, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.AcceptLanguage.ParseAdd(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);
        if (body is not null)
            request.Content = JsonContent.Create(body, body.GetType(), options: FirstPartyJson.Options);
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            throw await FirstPartyErrors.ReadAsync(response, cancellationToken).ConfigureAwait(false);

        return await response.Content.ReadFromJsonAsync<T>(FirstPartyJson.Options, cancellationToken).ConfigureAwait(false)
            ?? throw new HttpRequestException($"{path} answered with nothing.");
    }
}
