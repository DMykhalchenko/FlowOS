// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.Web.Localization;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Errors;

// #13687 — a booking refusal read by the one who adds SOMEBODY ELSE (the space, the leader). The domain sentence for a duplicate speaks to
// the person booked («Ви вже записані»), so here it names them instead, in the words of board EventLeaderAdd («уже є запис»).
internal static class SpaceBookingRefusal
{
    internal static string Text(IStringLocalizer<SharedResource> words, string code, string? name) =>
        code != DomainErrorCodes.Booking.DuplicateActiveBooking ? DomainErrorLocalizer.Localize(code)
        : string.IsNullOrWhiteSpace(name) ? words["Booking.ClientAlreadyBooked"].Value
        : words["Booking.AlreadyBookedNamed", name].Value;
}
