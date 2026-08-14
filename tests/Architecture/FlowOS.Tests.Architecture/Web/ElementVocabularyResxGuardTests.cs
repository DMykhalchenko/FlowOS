using System.Text;
using System.Xml.Linq;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Guard for #3880, backing <c>docs/product/avatar-nebula-ring.md</c> § <i>Wu Xing suppression rule</i>:
/// the five elements are an internal token mechanism, so their names must never reach a user's eyes.
///
/// <para>
/// <c>PractitionerDirectoryPageTests.Markup_NeverExposesAnElementName</c> already asserts this for the
/// rendered markup of <c>PractitionerDirectoryPage</c>. That guard is necessary and not sufficient: it
/// can only see a surface it renders. <c>Discover.FilterByElement</c> ("Filter by element" / "Фільтр за
/// елементом") sat in <c>PublicResource</c> for months after #4007 deleted the UI that read it —
/// invisible to a markup test precisely BECAUSE nothing rendered it, and one <c>@Localizer[…]</c> away
/// from being user-facing again.
/// </para>
///
/// <para>
/// So the guard is on the key namespace rather than on value text. A localizable string is by definition
/// destined to be read, so an element-named KEY is the defect whether or not a page happens to consume it
/// today — and it is the exact form the rule names: "Localization keys <c>Onboarding.Element.*</c> are
/// deprecated and must not be added back." Value text is deliberately NOT matched: "Fire", "Water" and
/// "Земля" are ordinary words that will legitimately appear in unrelated copy, and a guard that
/// over-blocks is a guard someone deletes.
/// </para>
/// </summary>
public sealed class ElementVocabularyResxGuardTests
{
    [Fact]
    public void NoResourceKeyNamesAWuXingElement()
    {
        var offenders = new List<string>();

        foreach (var file in ResxSurface.EnumerateAuthored())
        {
            var named = XDocument.Load(file)
                .Root!
                .Elements("data")
                .Select(d => (string?)d.Attribute("name"))
                .Where(n => !string.IsNullOrEmpty(n) && NamesAnElement(n!))
                .ToArray();

            if (named.Length > 0)
                offenders.Add($"{ResxSurface.Relative(file)}: {string.Join(", ", named)}");
        }

        Assert.True(offenders.Count == 0,
            "A localizable key named for the element mechanism is user-facing vocabulary by construction. "
          + "Element is signalled by COLOUR only (docs/product/avatar-nebula-ring.md § Wu Xing suppression "
          + "rule); group disciplines by name, never by element heading:\n  "
          + string.Join("\n  ", offenders));
    }

    // The guard has to be able to answer "no": these are the exact shapes that shipped and were removed
    // (Directory.Element.Wood, Onboarding.Element.*, Discover.FilterByElement), plus the ordinary keys
    // that must keep passing. Without this, a matcher that silently matched nothing would look identical
    // to a clean repo.
    [Theory]
    [InlineData("Directory.Element.Wood", true)]
    [InlineData("Onboarding.Element.Fire", true)]
    [InlineData("Discover.FilterByElement", true)]
    [InlineData("Feed.EarthTones", true)]
    // An element word glued to an acronym still names the element. Without a split inside a capital run
    // these read as one segment and pass silently — the gap a matcher test exists to expose.
    [InlineData("Common.UIElement", true)]
    [InlineData("Api.APIFire", true)]
    [InlineData("Directory.FilterByDiscipline", false)]
    [InlineData("Directory.Title", false)]
    [InlineData("Settings.Placement", false)]
    [InlineData("Checkout.Complementary", false)]
    [InlineData("Admin.HTTPStatus", false)]
    public void NamesAnElement_MatchesTheSuppressedVocabularyAndNothingElse(string key, bool expected)
        => Assert.Equal(expected, NamesAnElement(key));

    private static readonly string[] Suppressed =
        ["element", "elements", "wood", "fire", "earth", "metal", "water"];

    private static bool NamesAnElement(string key)
        // Segment-wise, so "Placement"/"Complementary" (which CONTAIN "element"/"metal") never match —
        // a substring search here is what would make this guard an over-blocker.
        => SplitWords(key).Any(segment => Suppressed.Contains(segment, StringComparer.OrdinalIgnoreCase));

    private static IEnumerable<string> SplitWords(string key)
    {
        var current = new StringBuilder();

        foreach (var ch in key)
        {
            if (!char.IsLetterOrDigit(ch))
            {
                if (current.Length > 0)
                    yield return Flush(current);

                continue;
            }

            // lower→Upper is a plain word boundary ("FilterBy" + "Element").
            if (char.IsUpper(ch) && current.Length > 0 && !char.IsUpper(current[^1]))
                yield return Flush(current);

            // A capital run ending in a lowercase splits before its LAST capital, which is where the next
            // word actually starts: "UIElement" → "UI" + "Element", "APIFire" → "API" + "Fire". Without
            // this the whole run is one segment and the element word inside it is never seen.
            else if (char.IsLower(ch) && current.Length > 1
                  && char.IsUpper(current[^1]) && char.IsUpper(current[^2]))
            {
                var carried = current[^1];
                current.Length--;
                yield return Flush(current);
                current.Append(carried);
            }

            current.Append(ch);
        }

        if (current.Length > 0)
            yield return current.ToString();

        static string Flush(StringBuilder sb)
        {
            var segment = sb.ToString();
            sb.Clear();
            return segment;
        }
    }
}
