using System.Xml.Linq;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Guard for #6133. #6117 renamed the bare, ambiguous "Шлях" (reads as a filesystem/route path in
/// Ukrainian, not "learning path") everywhere it enumerated in scope — but
/// <c>Enrollment.RowKind</c> (the student's own enrollment-cell row-kind label) and
/// <c>LearningPathEditor.NotFoundTitle</c> (the admin editor's empty state) were siblings that rename
/// never named, and stayed bare after #6117 merged. A live tester found the leftover copy in
/// production (#6133).
///
/// Per the ratified canon (docs/ui/pages/me/feed/spec.md line 243), every LearningPaths-domain surface
/// uses the full form "навчальний шлях(и)", never the bare form.
///
/// Pinned to these two specific keys rather than a repo-wide scan for the bare word: the resx corpus
/// already carries a handful of OTHER bare "шлях"-containing strings today (AdminResource.uk.resx:
/// ClientCard.ActionEnrol, EnrolSheet.Title, EnrolSheet.NoPublishedPaths, LearningPathEditor.NewTitle;
/// PublicResource.uk.resx: Feed.EnrollmentsEmpty) — flagged in #6133's own notes, not fixed there. A
/// repo-wide guard would have to either fail the build on those pre-existing strings or allowlist them,
/// and an allowlist is how a guard quietly stops meaning anything.
/// </summary>
public sealed class BareShlyakhCopyGuardTests
{
    [Theory]
    [InlineData("PublicResource.uk.resx", "Enrollment.RowKind", "Навчальний шлях")]
    [InlineData("AdminResource.uk.resx", "LearningPathEditor.NotFoundTitle", "Навчальний шлях не знайдено")]
    public void KeyUsesTheFullForm(string fileName, string key, string expected)
    {
        var file = Path.Combine(ResxSurface.RepoRoot, "src", "Web", "FlowOS.Web", "Resources", "Localization", fileName);

        var value = XDocument.Load(file).Root!.Elements("data")
            .Single(d => (string?)d.Attribute("name") == key)
            .Element("value")!.Value;

        Assert.Equal(expected, value);
    }
}
