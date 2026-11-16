// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;

namespace FlowOS.Web.Components.Shared;

/// <summary>
/// One tool of the landing's «Можливості» section (boards LandingFeatures, LandingPhoneFeatures): the resource number of its
/// name and line (<c>Home.Tool{N}Name</c> / <c>Home.Tool{N}Text</c>), the glyph, and what decides what the plate says.
/// The numbers are resource keys and stay put when the boards reorder or add a tool; the ORDER is the list's.
/// </summary>
/// <param name="Soon">Dashed «незабаром» whatever the flags say — a tool the boards still draw as unbuilt.</param>
/// <param name="SoonUntil">Dashed «незабаром» until this flag is on in the running environment (the function ships dark).</param>
/// <param name="ShownWith">The plate does not exist until this flag is on: a tool that is not built is not announced as a new tile.</param>
/// <param name="TextWith">The line of the board is shown when this flag is on; until then the line of before the boards of 14.11
/// (<c>Home.Tool{N}TextBefore</c>) — the words follow the function, never run ahead of it.</param>
public sealed record LandingTool(int Number, string Icon, bool Soon, ReleaseFlag? SoonUntil = null, ReleaseFlag? ShownWith = null, ReleaseFlag? TextWith = null);

/// <summary>
/// The 20 tools of the landing, in the boards' order, from this one list: the section reads nothing else. The owner's rule of 2026-11-14:
/// every change of the words comes out together with the production flag of its function, and until then the code shows the old words
/// (staging has every flag on, so it proves nothing here — the flags are read where the page runs).
/// </summary>
public static class LandingToolCatalogue
{
    public static IReadOnlyList<LandingTool> All { get; } =
    [
        new(1, "schedule", false),
        new(2, "payment", false),
        new(3, "clients", false),
        new(4, "room", false, TextWith: ReleaseFlags.LeasingFindHall),
        new(5, "online", false, TextWith: ReleaseFlags.IntegrationsGoogleMeetLink),
        new(6, "location-pin", false),
        new(7, "waitlist", false),
        new(19, "cancel", false, ShownWith: ReleaseFlags.SchedulingMinBookingsCancel),
        new(8, "notification", false),
        new(9, "warning-triangle", false, SoonUntil: ReleaseFlags.IntegrationsAirAlarmSource),
        new(10, "website", false, TextWith: ReleaseFlags.ClassesCatalogue),
        new(20, "plug", false, ShownWith: ReleaseFlags.IntegrationsGoogleBusinessProfile),
        new(11, "guide", false),
        new(12, "import", false),
        new(13, "shop", false),
        new(14, "collaboration", false),
        new(15, "inbox", false),
        new(16, "dashboard", false),
        new(17, "key", false),
        new(18, "import", false),
    ];

    /// <summary>How many plates the phone board draws before «Усі N →»; the rest wait for that state to be drawn.</summary>
    public const int PhoneVisible = 14;
}
