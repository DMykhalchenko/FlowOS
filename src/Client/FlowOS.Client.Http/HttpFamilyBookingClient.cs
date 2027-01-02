// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Net.Http.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.FirstParty;
using FlowOS.Web.Scheduling;

namespace FlowOS.ClientHttp;

// IFamilyBookingClient over /api/me/classes/{slotId}/family (#14075). The owner of the membership is the token's, so the actor is not sent; no family for the class is a 404, answered as null.
public sealed class HttpFamilyBookingClient(HttpClient http) : IFamilyBookingClient
{
    public async Task<FamilyBooking?> GetAsync(Guid slotId, PlatformActorId actor, CancellationToken cancellationToken)
    {
        using var response = await http.GetAsync($"/api/me/classes/{slotId}/family", cancellationToken).ConfigureAwait(false);
        if (response.StatusCode == HttpStatusCode.NotFound)
            return null;
        if (!response.IsSuccessStatusCode)
            throw await FirstPartyErrors.ReadAsync(response, cancellationToken).ConfigureAwait(false);

        return await response.Content.ReadFromJsonAsync<FamilyBooking>(FirstPartyJson.Options, cancellationToken).ConfigureAwait(false);
    }

    public async Task<int> BookAsync(Guid slotId, PlatformActorId actor, IReadOnlyCollection<Guid> childClientIds, CancellationToken cancellationToken)
    {
        using var response = await http.PostAsJsonAsync($"/api/me/classes/{slotId}/family", new { children = childClientIds }, cancellationToken).ConfigureAwait(false);
        // The membership no longer covers these people for this class: nobody was booked, and the sheet says who is in.
        if (response.StatusCode == HttpStatusCode.NotFound)
            return 0;
        if (!response.IsSuccessStatusCode)
            throw await FirstPartyErrors.ReadAsync(response, cancellationToken).ConfigureAwait(false);

        var answer = await response.Content.ReadFromJsonAsync<Booked>(FirstPartyJson.Options, cancellationToken).ConfigureAwait(false);
        return answer?.Count ?? 0;
    }

    public async Task<CancelOutcome> CancelAsync(Guid slotId, PlatformActorId actor, Guid bookingId, CancellationToken cancellationToken)
    {
        using var response = await http.DeleteAsync($"/api/me/classes/{slotId}/family/{bookingId}", cancellationToken).ConfigureAwait(false);
        if (response.IsSuccessStatusCode)
        {
            var answer = await response.Content.ReadFromJsonAsync<Cancelled>(FirstPartyJson.Options, cancellationToken).ConfigureAwait(false);
            return answer?.RefundKept == true ? CancelOutcome.CancelledWithoutRefund : CancelOutcome.Cancelled;
        }

        return response.StatusCode switch
        {
            HttpStatusCode.Conflict => CancelOutcome.ClassStarted,
            HttpStatusCode.NotFound or HttpStatusCode.BadRequest => CancelOutcome.Failed,
            _ => throw await FirstPartyErrors.ReadAsync(response, cancellationToken).ConfigureAwait(false),
        };
    }

    private sealed record Booked([property: System.Text.Json.Serialization.JsonPropertyName("booked")] int Count);

    private sealed record Cancelled([property: System.Text.Json.Serialization.JsonPropertyName("refund_kept")] bool RefundKept);
}
