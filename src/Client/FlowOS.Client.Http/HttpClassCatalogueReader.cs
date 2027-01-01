// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using FlowOS.Web.ClassCatalogue;
using FlowOS.Web.FirstParty;

namespace FlowOS.ClientHttp;

// The catalogue «Заняття» over /api/me/classes (#13990). «Not found» is an answer: there is no such page, or nothing to preview.
public sealed class HttpClassCatalogueReader(HttpClient http) : IClassCatalogueReader
{
    private const string Root = "/api/me/classes";

    public Task<ClassCataloguePageData?> ReadPageAsync(ClassCatalogueTarget target, CancellationToken cancellationToken) =>
        AskAsync<ClassCataloguePageData>(Root + QueryOf(target), cancellationToken);

    public Task<ClassCataloguePageContent?> ReadCalendarAsync(ClassCatalogueTarget target, CancellationToken cancellationToken) =>
        AskAsync<ClassCataloguePageContent>($"{Root}/calendar{QueryOf(target)}", cancellationToken);

    public Task<ClassCataloguePeek?> ReadPeekAsync(ClassCataloguePeekSubject subject, CancellationToken cancellationToken) =>
        AskAsync<ClassCataloguePeek>($"{Root}/peek?{(subject.Kind == ClassCataloguePeekKind.Teacher ? "teacher" : "space")}={Uri.EscapeDataString(subject.Slug)}", cancellationToken);

    private static string QueryOf(ClassCatalogueTarget target)
    {
        var named = new[] { ("city", target.City), ("group", target.Group), ("district", target.District) }.Where(p => p.Item2 is not null).Select(p => $"{p.Item1}={Uri.EscapeDataString(p.Item2!)}").ToList();
        return named.Count == 0 ? "" : "?" + string.Join('&', named);
    }

    private async Task<T?> AskAsync<T>(string path, CancellationToken cancellationToken) where T : class
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.AcceptLanguage.ParseAdd(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);

        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound)
            return null;
        if (!response.IsSuccessStatusCode)
            throw await FirstPartyErrors.ReadAsync(response, cancellationToken).ConfigureAwait(false);

        return await response.Content.ReadFromJsonAsync<T>(FirstPartyJson.Options, cancellationToken).ConfigureAwait(false)
            ?? throw new HttpRequestException($"{path} answered with nothing.");
    }
}
