// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Net.Http.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.FirstParty;
using FlowOS.Web.Public;
using FlowOS.Web.Scheduling;

namespace FlowOS.ClientHttp;

// The catalogue of teachers and spaces over /api/me/catalogue (#13973). The person is the token's, so the id is not sent.
public sealed class HttpDirectoryReader(HttpClient http) : IDirectoryReader
{
    private const string Root = "/api/me/catalogue";

    public Task<DirectoryOptions> ReadOptionsAsync(PlatformActorId? person, CancellationToken cancellationToken) =>
        AskAsync<DirectoryOptions>(HttpMethod.Get, Root, null, cancellationToken);

    public Task<DirectoryTeachers> ReadTeachersAsync(DirectoryTeachersRequest request, CancellationToken cancellationToken) =>
        AskAsync<DirectoryTeachers>(HttpMethod.Post, $"{Root}/teachers", request, cancellationToken);

    public Task<DirectorySpaces> ReadSpacesAsync(DirectorySpacesRequest request, CancellationToken cancellationToken) =>
        AskAsync<DirectorySpaces>(HttpMethod.Post, $"{Root}/spaces", request, cancellationToken);

    public Task<DirectoryTotals> ReadTotalsAsync(string? locality, CancellationToken cancellationToken) =>
        AskAsync<DirectoryTotals>(HttpMethod.Get, locality is null ? $"{Root}/totals" : $"{Root}/totals?locality={Uri.EscapeDataString(locality)}", null, cancellationToken);

    public Task<CatalogSchedule> ReadScheduleAsync(DirectoryScheduleRequest request, CancellationToken cancellationToken) =>
        AskAsync<CatalogSchedule>(HttpMethod.Post, $"{Root}/schedule", request, cancellationToken);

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
