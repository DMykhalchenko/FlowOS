// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Net.Http.Json;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.FirstParty;
using FlowOS.Web.Scheduling;

namespace FlowOS.ClientHttp;

// IPublicScheduleClient over /api/me/studios/{slug}/classes. The student slice has the calendar of one studio; the other members are public pages and the studio's own feeds,
// which the shell does not draw and the first-party API has no route for — they refuse, rather than answer with an empty list a page would show as «nothing scheduled».
public sealed class HttpPublicScheduleClient(HttpClient http) : IPublicScheduleClient
{
    public async Task<(string? StudioName, IReadOnlyList<PublicClassSlot> Slots, TrialClassPolicyResult Trial)> GetPublicCalendarAsync(
        string tenantSlug, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        var path = $"/api/me/studios/{Uri.EscapeDataString(tenantSlug)}/classes"
            + $"?from={Uri.EscapeDataString(from.ToString("O", CultureInfo.InvariantCulture))}&to={Uri.EscapeDataString(to.ToString("O", CultureInfo.InvariantCulture))}";
        using var response = await http.GetAsync(path, cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == System.Net.HttpStatusCode.NotFound)
            return (null, [], TrialClassPolicyResult.Disabled);

        if (!response.IsSuccessStatusCode)
            throw await FirstPartyErrors.ReadAsync(response, cancellationToken).ConfigureAwait(false);

        var calendar = await response.Content.ReadFromJsonAsync<FirstPartyCalendar>(FirstPartyJson.Options, cancellationToken).ConfigureAwait(false);
        return calendar is null ? (null, [], TrialClassPolicyResult.Disabled) : (calendar.StudioName, calendar.Slots, calendar.Trial);
    }

    public Task<(string? StudioName, IReadOnlyList<AvailableSlotDto> Slots)> GetPublicClassesAsync(string tenantSlug, CancellationToken cancellationToken) => NoRoute<(string? StudioName, IReadOnlyList<AvailableSlotDto> Slots)>();

    public Task<IReadOnlyList<PublicPractitionerSessionDto>> GetUpcomingClassesByInstructorAsync(Guid instructorActorId, CancellationToken cancellationToken) => NoRoute<IReadOnlyList<PublicPractitionerSessionDto>>();

    public Task<PublicSlotLookup> GetSlotDetailAsync(string tenantSlug, Guid slotId, CancellationToken cancellationToken) => NoRoute<PublicSlotLookup>();

    public Task<StudioNapProfile?> GetStudioNapProfileAsync(string tenantSlug, CancellationToken cancellationToken) => NoRoute<StudioNapProfile?>();

    public Task<string?> GetStudioFeedSubscribeUrlAsync(string tenantSlug, string webhookBaseUrl, CancellationToken cancellationToken) => NoRoute<string?>();

    public Task<CatalogSchedule> GetCatalogScheduleAsync(CatalogScheduleRequest request, CancellationToken cancellationToken) => NoRoute<CatalogSchedule>();

    private static Task<T> NoRoute<T>() => throw new NotSupportedException("The first-party API has no route for this read of the public schedule.");
}
