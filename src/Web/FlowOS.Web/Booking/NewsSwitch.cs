// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.CRM.Domain.ValueObjects;

namespace FlowOS.Web.Booking;

/// <summary>
/// The «Новини» switch of a booking form (DEC-457, #14021): on by default, and what a form posts and carries back tells a switch the person left on from one they turned on.
/// The person's choice is null while they have not touched the switch.
/// </summary>
internal static class NewsSwitch
{
    public const string QueryName = "guestNews";
    public const string TurnedOn = "true";
    public const string LeftOn = "left";
    public const string Off = "off";

    public static bool IsOn(bool? choice, bool byDefault) => choice ?? byDefault;

    public static string Posted(bool? choice, bool byDefault) => !IsOn(choice, byDefault) ? string.Empty : choice is null ? LeftOn : TurnedOn;

    public static MarketingConsentBasis? BasisOf(string? posted) => posted switch
    {
        TurnedOn => MarketingConsentBasis.TurnedOn,
        LeftOn => MarketingConsentBasis.LeftOn,
        _ => null,
    };

    public static MarketingConsentBasis? Basis(bool? choice, bool byDefault) => BasisOf(Posted(choice, byDefault));

    /// <summary>What a redirect back to the form says about the switch: off stays off, a switch turned on stays the person's own, one left on is left to the default again.</summary>
    public static string Carried(string? posted) => posted switch
    {
        TurnedOn => TurnedOn,
        LeftOn => LeftOn,
        _ => Off,
    };

    public static bool? Restore(string? carried) => carried switch
    {
        Off => false,
        TurnedOn => true,
        _ => null,
    };
}
