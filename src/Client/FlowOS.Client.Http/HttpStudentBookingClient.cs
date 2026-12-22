// SPDX-License-Identifier: Apache-2.0
using System.Net.Http.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Booking;
using FlowOS.Web.FirstParty;

namespace FlowOS.Client.Http;

// IStudentBookingClient over /api/me/*. The API answers for the person of the token (ADR-0032), so the actor the interface takes is not sent: a student's own client is the
// only one this shell has, and an actor that is not the token's would be a request the server cannot honour either.
public sealed class HttpStudentBookingClient(HttpClient http) : IStudentBookingClient
{
    public Task<IReadOnlyList<EnrichedBookingDto>> GetUpcomingBookingsAsync(PlatformActorId actorId, CancellationToken cancellationToken) =>
        ReadListAsync("/api/me/bookings", cancellationToken);

    public Task<IReadOnlyList<EnrichedBookingDto>> GetBookingHistoryAsync(PlatformActorId actorId, CancellationToken cancellationToken) =>
        ReadListAsync("/api/me/bookings/history", cancellationToken);

    // A teacher's view of one student's history: no route of the student slice carries it, and answering it from the student's own list would be a wrong answer, not a missing one.
    public Task<IReadOnlyList<EnrichedBookingDto>> GetBookingHistoryWithTeacherAsync(PlatformActorId studentActorId, PlatformActorId teacherActorId, CancellationToken cancellationToken) =>
        throw new NotSupportedException("The first-party API has no route for a teacher's view of a student's history.");

    private async Task<IReadOnlyList<EnrichedBookingDto>> ReadListAsync(string path, CancellationToken cancellationToken)
    {
        using var response = await http.GetAsync(path, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            throw await FirstPartyErrors.ReadAsync(response, cancellationToken).ConfigureAwait(false);

        return await response.Content.ReadFromJsonAsync<List<EnrichedBookingDto>>(FirstPartyJson.Options, cancellationToken).ConfigureAwait(false) ?? [];
    }
}
