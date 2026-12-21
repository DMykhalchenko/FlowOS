// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Booking;

/// <summary>
/// #6246 — one circuit's client IP, captured once at circuit start (see
/// <see cref="PublicBookingCircuitIpCaptureHandler"/>) and read later by
/// <c>BookingPage.SubmitGuestPhoneAsync</c>, which runs inside an already-connected InteractiveServer
/// circuit where <c>HttpContext</c> is no longer available (same constraint <c>ReadAttributionAsync</c>'s
/// own comment on <c>BookingPage.razor</c> names for the attribution cookie).
/// </summary>
public sealed class PublicBookingCircuitClientIp
{
    public string? Value { get; set; }
}
