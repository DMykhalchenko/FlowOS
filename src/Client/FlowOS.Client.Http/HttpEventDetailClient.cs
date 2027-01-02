// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Commands;
using FlowOS.Web.Booking;
using FlowOS.Web.Payments;
using FlowOS.Web.Scheduling;

namespace FlowOS.ClientHttp;

// IEventDetailClient over /api/me/bookings: book and cancel as the person of the token. The pay timing is not sent, because the shell never pays (a seat held with money owed
// answers BookedPaymentDue and the payment is finished on the web); the actor is not sent either, the token is the actor. Every member that has no route refuses, so a page that
// reaches one fails loudly in development instead of showing an empty answer as the truth.
public sealed class HttpEventDetailClient(HttpClient http) : IEventDetailClient
{
    public Task<RegisterOutcome> RegisterAsync(Guid slotId, PlatformActorId actor, BookingPayTiming timing, CancellationToken cancellationToken)
        => RegisterAsync(slotId, actor, timing, attendanceMode: null, cancellationToken);

    public async Task<RegisterOutcome> RegisterAsync(Guid slotId, PlatformActorId actor, BookingPayTiming timing, AttendanceMode? attendanceMode, CancellationToken cancellationToken)
    {
        // Only a hybrid class carries the choice of the hall or online.
        object body = attendanceMode is { } chosen ? new { slot_id = slotId, attendance = chosen.ToString() } : new { slot_id = slotId };
        using var response = await http.PostAsJsonAsync("/api/me/bookings", body, cancellationToken).ConfigureAwait(false);
        switch (response.StatusCode)
        {
            case HttpStatusCode.Created:
                return await ReadPaymentDueAsync(response, cancellationToken).ConfigureAwait(false) ? RegisterOutcome.BookedPaymentDue : RegisterOutcome.Booked;
            case HttpStatusCode.Accepted:
                return RegisterOutcome.Waitlisted;
            case HttpStatusCode.NotFound:
                return RegisterOutcome.NotFound;
            case HttpStatusCode.Conflict:
                return RegisterOutcome.BookingNotOpen;
            case HttpStatusCode.BadRequest:
                return RegisterOutcome.Failed;
            default:
                throw await FirstPartyErrors.ReadAsync(response, cancellationToken).ConfigureAwait(false);
        }
    }

    public async Task<CancelOutcome> CancelAsync(Guid slotId, Guid bookingId, string reasonCode, CancellationToken cancellationToken)
    {
        using var response = await http.DeleteAsync($"/api/me/bookings/{bookingId}", cancellationToken).ConfigureAwait(false);
        switch (response.StatusCode)
        {
            case HttpStatusCode.OK:
                using (var body = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false), cancellationToken: cancellationToken).ConfigureAwait(false))
                    return body.RootElement.TryGetProperty("refund_kept", out var kept) && kept.ValueKind == JsonValueKind.True ? CancelOutcome.CancelledWithoutRefund : CancelOutcome.Cancelled;
            case HttpStatusCode.Conflict:
                return CancelOutcome.ClassStarted;
            case HttpStatusCode.NotFound:
            case HttpStatusCode.BadRequest:
                return CancelOutcome.Failed;
            default:
                throw await FirstPartyErrors.ReadAsync(response, cancellationToken).ConfigureAwait(false);
        }
    }

    public Task<EventDetailViewModel?> GetAsync(Guid slotId, CancellationToken cancellationToken) => NoRoute<EventDetailViewModel?>();

    public Task<BookingPayFlow> GetBookingPayFlowAsync(Guid slotId, CancellationToken cancellationToken) => NoRoute<BookingPayFlow>();

    public Task<bool> HasUsableMembershipAsync(Guid tenantId, Guid slotId, PlatformActorId actor, CancellationToken cancellationToken) => NoRoute<bool>();

    public async Task<RegisterOutcome> JoinWaitlistAsync(Guid slotId, PlatformActorId actor, CancellationToken cancellationToken)
    {
        using var response = await http.PostAsync($"/api/me/classes/{slotId}/queue", null, cancellationToken).ConfigureAwait(false);
        return response.StatusCode switch
        {
            HttpStatusCode.Accepted => RegisterOutcome.Waitlisted,
            HttpStatusCode.NotFound => RegisterOutcome.NotFound,
            HttpStatusCode.Conflict => RegisterOutcome.BookingNotOpen,
            HttpStatusCode.BadRequest => RegisterOutcome.Failed,
            _ => throw await FirstPartyErrors.ReadAsync(response, cancellationToken).ConfigureAwait(false),
        };
    }

    public Task<bool> LeaveMyQueueAsync(Guid entryId, PlatformActorId actor, CancellationToken cancellationToken) => DeleteAsync($"/api/me/queue/{entryId}", cancellationToken);

    public Task<bool> DeclineMyOfferAsync(Guid slotId, Guid entryId, PlatformActorId actor, CancellationToken cancellationToken) =>
        DeleteAsync($"/api/me/classes/{slotId}/offer/{entryId}", cancellationToken);

    // False: it was not the person's, or is no longer there.
    private async Task<bool> DeleteAsync(string path, CancellationToken cancellationToken)
    {
        using var response = await http.DeleteAsync(path, cancellationToken).ConfigureAwait(false);
        return response.StatusCode switch
        {
            HttpStatusCode.NoContent => true,
            HttpStatusCode.NotFound => false,
            _ => throw await FirstPartyErrors.ReadAsync(response, cancellationToken).ConfigureAwait(false),
        };
    }

    public Task<Guid?> GetMyBookingIdAsync(Guid slotId, PlatformActorId actor, CancellationToken cancellationToken) => NoRoute<Guid?>();

    public Task<(bool IsTrial, bool IsDiscounted)> IsMyBookingTrialAsync(Guid slotId, Guid bookingId, PlatformActorId actor, CancellationToken cancellationToken) => NoRoute<(bool, bool)>();

    public Task<TrialEligibility> GetTrialEligibilityAsync(Guid slotId, PlatformActorId actor, CancellationToken cancellationToken) => NoRoute<TrialEligibility>();

    public Task<CouponOffer?> GetCouponOfferAsync(Guid slotId, PlatformActorId actor, CancellationToken cancellationToken) => NoRoute<CouponOffer?>();

    public Task<BookingPaymentState?> GetBookingPaymentStateAsync(Guid slotId, Guid bookingId, CancellationToken cancellationToken) => NoRoute<BookingPaymentState?>();

    public Task<OnlineCheckoutResult?> InitiateBookingPaymentAsync(
        Guid slotId, Guid bookingId, PlatformActorId actor, string callbackUrl, string monobankWebHookUrl, string returnUrl, CancellationToken cancellationToken) =>
        NoRoute<OnlineCheckoutResult?>();

    public Task<OnlineCheckoutResult?> InitiateGuestBookingPaymentAsync(
        string token, string callbackUrl, string monobankWebHookUrl, string returnUrl, CancellationToken cancellationToken) => NoRoute<OnlineCheckoutResult?>();

    public Task<FlowOS.Web.Practitioner.PractitionerCalendarConflictDto?> GetCalendarConflictAsync(
        Guid slotId, PlatformActorId instructorActorId, DateTimeOffset startUtc, DateTimeOffset endUtc, CancellationToken cancellationToken) =>
        NoRoute<FlowOS.Web.Practitioner.PractitionerCalendarConflictDto?>();

    private static async Task<bool> ReadPaymentDueAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        using var body = await JsonDocument.ParseAsync(await response.Content.ReadAsStreamAsync(cancellationToken).ConfigureAwait(false), cancellationToken: cancellationToken).ConfigureAwait(false);
        return body.RootElement.TryGetProperty("payment_due", out var due) && due.ValueKind == JsonValueKind.True;
    }

    private static Task<T> NoRoute<T>() => throw new NotSupportedException("The first-party API has no route for this read of the event.");
}
