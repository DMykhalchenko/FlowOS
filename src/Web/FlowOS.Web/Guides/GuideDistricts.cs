// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Guides;

/// <summary>
/// Which guide is about which district (#10476): a guide is about the district its embedded block of classes names (<c>:::classes city=kyiv group=yoga district=podil</c>), so the link from a space, a catalogue page or a
/// district page to its guide is read from the guides themselves, never a second list somebody has to keep. When several guides name the same district (#13906), the guide of the direction asked for wins:
/// first the one whose main block is of that group, then one that has any block of it, then any guide of the district; the most recently updated wins within a step.
/// </summary>
public static class GuideDistricts
{
    public static Guide? ForDistrict(this IGuideCatalogue guides, string city, string district, string group)
    {
        var about = guides.All.Where(g => g.BlockFor(city, district) is not null).ToList();
        return about.FirstOrDefault(g => IsOf(g.BlockFor(city, district)!, group))
            ?? about.FirstOrDefault(g => g.Blocks.OfType<GuideClassesBlock>().Any(b => Is(b, city, district) && IsOf(b, group)))
            ?? about.FirstOrDefault();
    }

    /// <summary>The block that names the district — its group is the one the link's words use («йога на Подолі»).</summary>
    public static GuideClassesBlock? BlockFor(this Guide guide, string city, string district) =>
        guide.Blocks.OfType<GuideClassesBlock>().FirstOrDefault(b => Is(b, city, district));

    private static bool Is(GuideClassesBlock block, string city, string district) =>
        string.Equals(block.City, city, StringComparison.Ordinal) && string.Equals(block.District, district, StringComparison.Ordinal);

    private static bool IsOf(GuideClassesBlock block, string group) => string.Equals(block.Group, group, StringComparison.Ordinal);
}
