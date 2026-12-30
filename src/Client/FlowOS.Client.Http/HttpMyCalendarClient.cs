// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Net.Http.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Feed;
using FlowOS.Web.FirstParty;

namespace FlowOS.ClientHttp;

// IMyCalendarClient over /api/me/calendar (#13874). A photo is the key of a file of the server, and the page that shows it here is not the server's, so its address is made whole.
public sealed class HttpMyCalendarClient(HttpClient http) : IMyCalendarClient
{
    public async Task<MyCalendar> GetAsync(PlatformActorId actor, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        var read = await ReadAsync<MyCalendar>("/api/me/calendar", from, to, cancellationToken).ConfigureAwait(false);
        return read is null ? new MyCalendar(false, []) : read with { Classes = Whole(read.Classes) };
    }

    public async Task<IReadOnlyList<CalendarClass>> GetFollowedAsync(PlatformActorId actor, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) =>
        Whole(await ReadAsync<IReadOnlyList<CalendarClass>>("/api/me/calendar/followed", from, to, cancellationToken).ConfigureAwait(false) ?? []);

    private async Task<T?> ReadAsync<T>(string path, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, $"{path}?from={At(from)}&to={At(to)}");
        request.Headers.AcceptLanguage.ParseAdd(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            throw await FirstPartyErrors.ReadAsync(response, cancellationToken).ConfigureAwait(false);

        return await response.Content.ReadFromJsonAsync<T>(FirstPartyJson.Options, cancellationToken).ConfigureAwait(false);
    }

    private static string At(DateTimeOffset instant) => Uri.EscapeDataString(instant.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture));

    private IReadOnlyList<CalendarClass> Whole(IReadOnlyList<CalendarClass> classes) =>
        [.. classes.Select(c => c.InstructorPhotoUrl is { Length: > 0 } photo && http.BaseAddress is { } host ? c with { InstructorPhotoUrl = new Uri(host, $"/media/{photo}").AbsoluteUri } : c)];
}
