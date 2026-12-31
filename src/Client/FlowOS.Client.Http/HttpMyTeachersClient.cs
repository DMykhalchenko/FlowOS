// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Net;
using System.Net.Http.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.FirstParty;
using FlowOS.Web.People;
using FlowOS.Web.Relationships;
using FlowOS.Web.Scheduling;

namespace FlowOS.ClientHttp;

// «Викладачі» over /api/me/teachers (#13923). The person is the token's, so the id is not sent. The page that shows a picture here is not the server's, so its address is made whole.
public sealed class HttpMyTeachersClient(HttpClient http) : IMyTeachersClient, IMyTeachersPageReader
{
    private const string Root = "/api/me/teachers";

    public async Task<MyTeachersDto> GetAsync(PlatformActorId studentId, CancellationToken cancellationToken) => (await ReadAsync(studentId, cancellationToken).ConfigureAwait(false)).Mine;

    public async Task<MyTeachersPageDto> ReadAsync(PlatformActorId student, CancellationToken cancellationToken)
    {
        var page = await AskAsync<MyTeachersPageDto>(HttpMethod.Get, Root, null, cancellationToken).ConfigureAwait(false);
        return page with
        {
            Mine = page.Mine with
            {
                Teachers = [.. page.Mine.Teachers.Select(t => t with { AvatarUrl = Whole(t.AvatarUrl) })],
                Spaces = [.. page.Mine.Spaces.Select(s => s with { LogoRef = string.IsNullOrEmpty(s.LogoRef) ? null : Whole($"/media/{s.LogoRef}") })],
            },
            Followed = Whole(page.Followed),
        };
    }

    public async Task<TeachersNearbyDto> ReadNearbyAsync(PlatformActorId student, bool everywhere, CancellationToken cancellationToken)
    {
        var nearby = await AskAsync<TeachersNearbyDto>(HttpMethod.Get, everywhere ? $"{Root}/nearby?everywhere=true" : $"{Root}/nearby", null, cancellationToken).ConfigureAwait(false);
        return nearby with { Rows = [.. nearby.Rows.Select(r => r with { PictureUrl = Whole(r.PictureUrl) })] };
    }

    public Task<MyTeacherCardDto> GetCardAsync(PlatformActorId studentId, PlatformActorId teacherId, CancellationToken cancellationToken) =>
        AskAsync<MyTeacherCardDto>(HttpMethod.Get, $"{Root}/{teacherId.Value}", null, cancellationToken);

    public Task<CatalogSubjectSchedule> ReadScheduleAsync(Guid subject, bool isSpace, CancellationToken cancellationToken) =>
        AskAsync<CatalogSubjectSchedule>(HttpMethod.Get, isSpace ? $"{Root}/spaces/{subject}/schedule" : $"{Root}/{subject}/schedule", null, cancellationToken);

    public async Task<IReadOnlyList<FollowedPractitionerRow>> SetFavoriteAsync(PlatformActorId student, PlatformActorId teacher, bool favorite, CancellationToken cancellationToken) =>
        Whole(await AskAsync<IReadOnlyList<FollowedPractitionerRow>>(HttpMethod.Put, $"{Root}/{teacher.Value}/favorite", new { favorite }, cancellationToken).ConfigureAwait(false));

    public async Task SetDisclosureAsync(PlatformActorId studentId, PlatformActorId teacherId, TeacherContactDisclosureKind channel, bool? show, CancellationToken cancellationToken)
    {
        var name = channel == TeacherContactDisclosureKind.Phone ? "phone" : "email";
        using var response = await SendAsync(HttpMethod.Put, $"{Root}/{teacherId.Value}/contacts/{name}", new { show }, cancellationToken).ConfigureAwait(false);
    }

    public async Task RemoveAsync(PlatformActorId studentId, PlatformActorId teacherId, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(HttpMethod.Delete, $"{Root}/{teacherId.Value}", null, cancellationToken).ConfigureAwait(false);
    }

    private IReadOnlyList<FollowedPractitionerRow> Whole(IReadOnlyList<FollowedPractitionerRow> rows) => [.. rows.Select(r => r with { PhotoUrl = Whole(r.PhotoUrl) })];

    private string? Whole(string? address) => address is { Length: > 0 } && http.BaseAddress is { } host ? new Uri(host, address).AbsoluteUri : address;

    private async Task<T> AskAsync<T>(HttpMethod method, string path, object? body, CancellationToken cancellationToken)
    {
        using var response = await SendAsync(method, path, body, cancellationToken).ConfigureAwait(false);
        return await response.Content.ReadFromJsonAsync<T>(FirstPartyJson.Options, cancellationToken).ConfigureAwait(false)
            ?? throw new HttpRequestException($"{path} answered with nothing.");
    }

    private async Task<HttpResponseMessage> SendAsync(HttpMethod method, string path, object? body, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, path);
        request.Headers.AcceptLanguage.ParseAdd(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);
        if (body is not null)
            request.Content = JsonContent.Create(body, body.GetType(), options: FirstPartyJson.Options);
        var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (response.IsSuccessStatusCode)
            return response;

        using (response)
        {
            // The sheet reads a refusal of the domain as the server throws it.
            throw await FirstPartyErrors.ReadAsync(response, cancellationToken).ConfigureAwait(false) switch
            {
                FirstPartyApiException { Status: HttpStatusCode.Conflict } e when DomainErrorLocalizer.IsDomainErrorCode(e.Error) => new InvalidOperationException(e.Error),
                var other => other,
            };
        }
    }
}
