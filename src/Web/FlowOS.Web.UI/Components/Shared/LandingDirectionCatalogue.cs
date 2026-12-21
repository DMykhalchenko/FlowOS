// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Shared;

/// <summary>
/// One direction of the landing's «Напрями» section (boards LandingDirections, W20-06, and LandingPhoneDirections, W20-08):
/// the catalogue key that <c>/practitioners?dir=</c> takes (#7687), the resource number of its name and line
/// (<c>Home.Dir{N}Name</c> / <c>Home.Dir{N}Lines</c>), the glyph as the board draws it, and whether it carries the
/// «веде фахівець…» note and «незабаром».
/// </summary>
public sealed record LandingDirection(int Number, string Key, string GlyphMarkup, bool HasNote);

/// <summary>
/// The nine directions of D49-D2, in the boards' order, from this one list; the keys are those of
/// <c>config/disciplines/taxonomy.json</c> v4. The glyphs are the vector outlines of the boards (24 × 24, stroke only).
/// </summary>
public static class LandingDirectionCatalogue
{
    public static IReadOnlyList<LandingDirection> All { get; } =
    [
        new(1, "movement-body", "<circle cx=\"12\" cy=\"4.5\" r=\"2\"></circle><path d=\"M12 7v6l-4 7M12 13l4 7M5 9.5l7-1 7 1\"></path>", false),
        new(2, "psychological-support", "<path d=\"M12 20s-7-4.3-7-9.5A3.8 3.8 0 0 1 12 8a3.8 3.8 0 0 1 7 2.5C19 15.7 12 20 12 20z\"></path>", true),
        new(3, "first-aid-safety", "<rect x=\"4\" y=\"4\" width=\"16\" height=\"16\" rx=\"3\"></rect><path d=\"M12 8v8M8 12h8\"></path>", false),
        new(4, "rehabilitation", "<path d=\"M3 12h4l2-4 3 8 2-4h7\"></path>", false),
        new(5, "music", "<path d=\"M9 18V5l11-2v13\"></path><circle cx=\"6.5\" cy=\"18\" r=\"2.5\"></circle><circle cx=\"17.5\" cy=\"16\" r=\"2.5\"></circle>", false),
        new(6, "arts-crafts", "<path d=\"M12 3a9 9 0 1 0 0 18c1.2 0 1.8-.8 1.8-1.8 0-1.3-1-1.6-1-2.8 0-1 .8-1.6 1.8-1.6H17a4 4 0 0 0 4-4C21 6.5 17 3 12 3z\"></path><circle cx=\"7.5\" cy=\"11\" r=\"1\"></circle><circle cx=\"10\" cy=\"7\" r=\"1\"></circle><circle cx=\"15\" cy=\"7\" r=\"1\"></circle>", false),
        new(7, "languages", "<path d=\"M4 5h10v7H8l-4 3z\"></path><path d=\"M14 9h6v7l-3-2h-5v-2\"></path>", false),
        new(8, "mind-breath", "<path d=\"M3 9h11a3 3 0 1 0-3-3M3 14h15a3 3 0 1 1-3 3M3 19h6\"></path>", false),
        new(9, "skills", "<path d=\"M9 18h6M10 21h4M12 3a6 6 0 0 0-3.5 10.9c.6.5 1 1.2 1 2V16h5v-.1c0-.8.4-1.5 1-2A6 6 0 0 0 12 3z\"></path>", false),
    ];

    /// <summary>«Для кого»: the audiences the boards list, the first five built, the last four dashed «незабаром» (DEC-354).</summary>
    public const int AudienceCount = 9;

    public const int AudiencesBuilt = 5;

    /// <summary>How many chips the phone board draws; the rest are on the 1440 board only.</summary>
    public const int AudiencesPhone = 6;
}
