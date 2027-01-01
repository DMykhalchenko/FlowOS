// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.FirstParty;
using FlowOS.Web.Relationships;

namespace FlowOS.ClientHttp;

// The form «Шукаю» of a link over /api/me/catalogue/{spaces|teachers}/{slug}/request and, for the general one, /api/me/requests (#14038). The person is the token's, so the id is not sent.
public sealed class HttpSeekFormReader(HttpClient http) : ISeekFormReader
{
    private const string General = "/api/me/requests";

    public Task<SeekFormView?> FindAsync(SeekTargetKind kind, string slug, CancellationToken cancellationToken) => kind == SeekTargetKind.General
        ? throw new ArgumentException("The general form belongs to nobody, so there is nothing to read.", nameof(kind))
        : SendAsync<SeekFormView>(HttpMethod.Get, PathOf(kind, slug), null, cancellationToken);

    public async Task<Guid?> SendAsync(PlatformActorId student, SeekTargetKind kind, string slug, SeekRequestDraft draft, CancellationToken cancellationToken) =>
        (await SendAsync<Sent>(HttpMethod.Post, PathOf(kind, slug), draft, cancellationToken).ConfigureAwait(false))?.Id;

    public Task<SeekRequestSent?> GetSentAsync(PlatformActorId student, SeekTargetKind kind, string slug, Guid requestId, CancellationToken cancellationToken) =>
        SendAsync<SeekRequestSent>(HttpMethod.Get, $"{PathOf(kind, slug)}/{requestId}", null, cancellationToken);

    private static string PathOf(SeekTargetKind kind, string slug) => kind switch
    {
        SeekTargetKind.Space => $"/api/me/catalogue/spaces/{Uri.EscapeDataString(slug)}/request",
        SeekTargetKind.Teacher => $"/api/me/catalogue/teachers/{Uri.EscapeDataString(slug)}/request",
        _ => General,
    };

    private async Task<T?> SendAsync<T>(HttpMethod method, string path, SeekRequestDraft? draft, CancellationToken cancellationToken) where T : class
    {
        using var request = new HttpRequestMessage(method, path) { Content = draft is null ? null : JsonContent.Create(draft, options: FirstPartyJson.Options) };
        request.Headers.AcceptLanguage.ParseAdd(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            var refusal = await FirstPartyErrors.ReadAsync(response, cancellationToken).ConfigureAwait(false);
            // The switched-off form is a 404 as well, and it is not the same answer as an unknown link.
            if (response.StatusCode == HttpStatusCode.NotFound && refusal is FirstPartyApiException { Error: "not_found" })
                return null;
            throw refusal;
        }

        return await response.Content.ReadFromJsonAsync<T>(FirstPartyJson.Options, cancellationToken).ConfigureAwait(false)
            ?? throw new HttpRequestException($"{path} answered with nothing.");
    }

    private sealed record Sent(Guid Id);
}
