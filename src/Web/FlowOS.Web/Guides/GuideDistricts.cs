// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Guides;

/// <summary>
/// Which guide is about which district (#10476): a guide is about the district its embedded block of classes names (<c>:::classes city=kyiv group=yoga district=podil</c>), so the link from a space, a catalogue page or a
/// district page to its guide is read from the guides themselves, never a second list somebody has to keep. The most recently updated guide wins when two name the same district.
/// </summary>
public static class GuideDistricts
{
    public static Guide? ForDistrict(this IGuideCatalogue guides, string city, string district) =>
        guides.All.FirstOrDefault(g => g.Blocks.OfType<GuideClassesBlock>().Any(b => Is(b, city, district)));

    /// <summary>The block that names the district — its group is the one the link's words use («йога на Подолі»).</summary>
    public static GuideClassesBlock? BlockFor(this Guide guide, string city, string district) =>
        guide.Blocks.OfType<GuideClassesBlock>().FirstOrDefault(b => Is(b, city, district));

    private static bool Is(GuideClassesBlock block, string city, string district) =>
        string.Equals(block.City, city, StringComparison.Ordinal) && string.Equals(block.District, district, StringComparison.Ordinal);
}
