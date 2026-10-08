using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Guard for #7162 (component-canon §4b, <c>docs/ui/components/AssistRow/spec.md</c> → <i>Detail: a fact, not
/// a caption</i>): an <c>AssistRow</c> <c>Detail</c> is clipped to one line, so a sentence longer than the row
/// shows its first words and an ellipsis — and on a phone, nothing at all. The budget is a fact or a state in
/// at most 40 characters of uk text.
///
/// <para>
/// The guard resolves every <c>Detail="@…["Key"]"</c> on an <c>AssistRow</c> to its uk value, so it reads the
/// string the person would actually see. A <c>Detail</c> built from a variable or a conditional cannot be
/// resolved from source and is not covered; those are state values (a status, a count), which is what the rule
/// allows. <c>DetailContent</c> wraps by design and has no <c>Detail</c> attribute, so it is outside the scan.
/// </para>
/// </summary>
public sealed class AssistRowDetailBudgetGuardTests
{
    private const int Budget = 40;

    // Rows that deliberately exceed the budget. Empty by design: a new entry needs a stated reason here and in
    // the AssistRow spec, because the alternative to an allowlist entry is deleting the sentence.
    private static readonly HashSet<string> Allowlist = [];

    private static readonly Regex AssistRowTag = new(@"<AssistRow\b.*?(?:/>|>[ \t]*\r?\n)", RegexOptions.Singleline | RegexOptions.Compiled);
    private static readonly Regex LiteralDetail = new(@"\bDetail=""@\w+\[""([^""]+)""\]", RegexOptions.Compiled);

    [Fact]
    public void EveryLiteralAssistRowDetail_FitsTheBudget()
    {
        var uk = LoadUkValues();
        var resolved = 0;
        var offenders = new List<string>();

        foreach (var (file, key) in EnumerateLiteralDetailKeys())
        {
            if (!uk.TryGetValue(key, out var value))
                continue;

            resolved++;
            if (value.Trim().Length > Budget && !Allowlist.Contains(key))
                offenders.Add($"{file}: {key} ({value.Trim().Length}) «{value.Trim()}»");
        }

        Assert.True(resolved >= 3, $"The scan resolved only {resolved} Detail keys; the extractor has stopped matching and would pass anything.");
        Assert.True(offenders.Count == 0,
            $"An AssistRow Detail is one clipped line: at most {Budget} characters (uk), a fact or a state, never a sentence. "
          + "Delete it, or shorten it to the fact (component-canon §4b):\n  "
          + string.Join("\n  ", offenders));
    }

    [Fact]
    public void TheExtractor_CanAnswerNo()
    {
        const string razor = "<AssistRow Icon=\"plus\"\n    Title=\"@Localizer[\"A.Title\"]\"\n    Detail=\"@Localizer[\"A.Hint\"]\"\n    OnClick=\"Go\" />\n";

        var keys = AssistRowTag.Matches(razor)
            .Select(m => LiteralDetail.Match(m.Value))
            .Where(m => m.Success)
            .Select(m => m.Groups[1].Value)
            .ToArray();

        Assert.Equal(["A.Hint"], keys);
    }

    private static IEnumerable<(string File, string Key)> EnumerateLiteralDetailKeys()
    {
        var web = Path.Combine(ResxSurface.RepoRoot, "src", "Web");
        foreach (var file in Directory.EnumerateFiles(web, "*.razor", SearchOption.AllDirectories))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
                continue;

            var text = File.ReadAllText(file);
            foreach (Match tag in AssistRowTag.Matches(text))
            {
                var detail = LiteralDetail.Match(tag.Value);
                if (detail.Success)
                    yield return (ResxSurface.Relative(file), detail.Groups[1].Value);
            }
        }
    }

    private static Dictionary<string, string> LoadUkValues()
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var file in ResxSurface.EnumerateAuthored().Where(f => f.EndsWith(".uk.resx", StringComparison.Ordinal)))
        {
            foreach (var data in XDocument.Load(file).Root!.Elements("data"))
            {
                var name = (string?)data.Attribute("name");
                if (!string.IsNullOrEmpty(name))
                    values[name] = (string?)data.Element("value") ?? string.Empty;
            }
        }

        return values;
    }
}
