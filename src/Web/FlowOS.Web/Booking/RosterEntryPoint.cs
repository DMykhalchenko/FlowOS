// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Attribution;
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Web.Booking;

/// <summary>
/// #7635 (DEC-341, board EventDesk) — the one word in the host's roster that says where a person booked: «QR», «віджет»,
/// «карти» when the arrival carried that entry point's mark, otherwise the door the booking was made through — «сторінка» (D52-X62)
/// or «застосунок». Null when neither is known (a staff booking, a row from before the door was recorded): the cell stays empty.
/// </summary>
public enum RosterEntryPoint
{
    Qr,
    Widget,
    Maps,
    PublicPage,
    App,
}

public static class RosterEntryPoints
{
    public static RosterEntryPoint? Of(AttributionInfo? attribution, BookedThrough? bookedThrough) =>
        AttributionChannelClassifier.Classify(attribution) switch
        {
            AttributionChannel.Qr => RosterEntryPoint.Qr,
            AttributionChannel.Widget => RosterEntryPoint.Widget,
            AttributionChannel.Maps => RosterEntryPoint.Maps,
            _ => bookedThrough switch
            {
                BookedThrough.PublicPage => RosterEntryPoint.PublicPage,
                BookedThrough.App => RosterEntryPoint.App,
                _ => null,
            },
        };
}
