using System.Xml.Linq;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Guard for #6133, superseded in scope by #6265. #6117 renamed the bare, ambiguous "Шлях" (reads as
/// a filesystem/route path in Ukrainian, not "learning path") everywhere it enumerated in scope — but
/// <c>Enrollment.RowKind</c> (the student's own enrollment-cell row-kind label) and
/// <c>LearningPathEditor.NotFoundTitle</c> (the admin editor's empty state) were siblings that rename
/// never named, and stayed bare after #6117 merged. A live tester found the leftover copy in
/// production (#6133).
///
/// #6265 (owner ruling) retired "шлях" from user-facing text entirely — "план навчання" replaces it
/// everywhere, including the "навчальний шлях(и)" full form #6117/#6133 were pinning. The domain type
/// `LearningPath`/`LearningPathsId` and every resx KEY keep their names (copy-only change); these two
/// values move with the rest of the corpus rather than staying an intentional bare-form exception.
///
/// Per the ratified canon (docs/ui/pages/me/feed/spec.md line 249), every LearningPaths-domain surface
/// uses the full form "план(и) навчання", never "шлях" in any form.
/// </summary>
public sealed class BareShlyakhCopyGuardTests
{
    [Theory]
    [InlineData("PublicResource.uk.resx", "Enrollment.RowKind", "План навчання")]
    [InlineData("AdminResource.uk.resx", "LearningPathEditor.NotFoundTitle", "План навчання не знайдено")]
    public void KeyUsesTheFullForm(string fileName, string key, string expected)
    {
        var file = Path.Combine(ResxSurface.RepoRoot, "src", "Web", "FlowOS.Web.UI", "Resources", "Localization", fileName);

        var value = XDocument.Load(file).Root!.Elements("data")
            .Single(d => (string?)d.Attribute("name") == key)
            .Element("value")!.Value;

        Assert.Equal(expected, value);
    }
}
