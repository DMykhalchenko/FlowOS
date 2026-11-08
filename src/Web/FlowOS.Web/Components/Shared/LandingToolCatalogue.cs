// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Shared;

/// <summary>
/// One tool of the landing's «Можливості» section (board LandingFeatures, W20-05): the resource number of its
/// name and line (<c>Home.Tool{N}Name</c> / <c>Home.Tool{N}Text</c>), the glyph, and whether it is built yet.
/// </summary>
public sealed record LandingTool(int Number, string Icon, bool Soon);

/// <summary>
/// The 18 tools of the landing, in the boards' order, from this one list: the section reads nothing else, so a
/// tool that ships changes one flag here and its dashed «незабаром» plate becomes a plain one. The marks are the
/// boards' (LandingFeatures and LandingPhoneFeatures agree on all seven).
/// </summary>
public static class LandingToolCatalogue
{
    public static IReadOnlyList<LandingTool> All { get; } =
    [
        new(1, "schedule", false),
        new(2, "payment", false),
        new(3, "clients", false),
        new(4, "room", false),
        new(5, "online", false),
        new(6, "location-pin", false),
        new(7, "waitlist", false),
        new(8, "notification", false),
        new(9, "warning-triangle", true),
        new(10, "website", false),
        new(11, "guide", false),
        new(12, "import", false),
        new(13, "shop", false),
        new(14, "collaboration", true),
        new(15, "inbox", false),
        new(16, "dashboard", false),
        new(17, "key", true),
        new(18, "import", true),
    ];

    /// <summary>How many tools the phone board draws before «Усі 18 →»; the rest wait for that state to be drawn.</summary>
    public const int PhoneVisible = 14;
}
