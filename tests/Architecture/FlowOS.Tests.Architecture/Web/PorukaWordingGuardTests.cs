using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// Guard for #6312. «Порука»/«Poruka» read as mutual cover-up («кругова порука») or loan-guarantor
/// vocabulary («поручитель», «договір поруки») to a Ukrainian reader — the opposite of what the
/// mechanism means (a studio vouching for a practitioner it works with, DEC-020). The owner replaced
/// every user-facing occurrence with «Студія ручається» / «Поручитися» (EN "Vouched for by the
/// studio" / "Vouch for") — see DEC-020's UI Copy Amendment.
///
/// This is copy-only: resource KEYS and C# identifiers may keep the <c>Poruka</c> identifier (e.g.
/// <c>Instructors.GrantPoruka</c>, <c>DomainErrorCodes.StudioCollaboration.PorukaAlreadyGranted</c>),
/// matching the domain identifier (<c>GrantPorukaCommand</c>, <c>PorukaGranted</c>,
/// <c>TrustActType.PorukaGranted</c>), which is unchanged. Only rendered text — a resx VALUE, or a
/// <c>*Localizer.cs</c> dictionary VALUE — is asserted here.
/// </summary>
public sealed class PorukaWordingGuardTests
{
    [Fact]
    public void NoResxValueNamesTheOldWord()
    {
        var offenders = new List<string>();

        foreach (var file in ResxSurface.EnumerateAuthored())
        {
            var hits = XDocument.Load(file)
                .Root!
                .Elements("data")
                .Select(d => new
                {
                    Key = (string?)d.Attribute("name"),
                    Value = d.Element("value")?.Value,
                })
                .Where(d => d.Value is not null && NamesTheOldWord(d.Value))
                .Select(d => d.Key)
                .ToArray();

            if (hits.Length > 0)
                offenders.Add($"{ResxSurface.Relative(file)}: {string.Join(", ", hits)}");
        }

        Assert.True(offenders.Count == 0,
            "«Порука»/«Poruka» must not reach user-facing text (#6312) — only the resource KEY may "
          + "keep the Poruka identifier:\n  " + string.Join("\n  ", offenders));
    }

    // A resx-only sweep missed exactly this class of leak once already: DomainErrorLocalizer.cs's
    // hardcoded refusal-message dictionary still read «Поруку для цієї співпраці вже надано.» after
    // the resx guard above was green (#6312 review). Scoped to `*Localizer.cs` — a blanket sweep of
    // every string literal under src/ also matches legitimate identifier-as-string uses this rename
    // does not touch (EF's `b.Property<bool>("PorukaGranted")`, `HasColumnName("poruka_granted")`,
    // `DomainErrorCodes.StudioCollaboration.PorukaAlreadyGranted`'s own `"studio_collaboration.…"`
    // error-code constant) — those are keys, not the rendered message, exactly like a resx KEY. Only
    // a dictionary VALUE — the text after `] = "`, which is what a user actually reads — is checked.
    [Fact]
    public void NoLocalizerDictionaryValueNamesTheOldWord()
    {
        var offenders = new List<string>();
        var dictionaryValue = new Regex("]\\s*=\\s*(\"(?:[^\"\\\\]|\\\\.)*\")", RegexOptions.Compiled);

        foreach (var file in Directory.EnumerateFiles(
            Path.Combine(ResxSurface.RepoRoot, "src"), "*Localizer.cs", SearchOption.AllDirectories))
        {
            if (file.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
             || file.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
                continue;

            var lineNumber = 0;
            var hits = new List<string>();
            foreach (var line in File.ReadLines(file))
            {
                lineNumber++;
                foreach (Match m in dictionaryValue.Matches(line))
                {
                    if (NamesTheOldWord(m.Groups[1].Value))
                        hits.Add($"line {lineNumber}: {m.Groups[1].Value}");
                }
            }

            if (hits.Count > 0)
                offenders.Add($"{ResxSurface.Relative(file)}: {string.Join("; ", hits)}");
        }

        Assert.True(offenders.Count == 0,
            "«Порука»/«Poruka» must not reach user-facing text (#6312) — a *Localizer.cs entry's KEY "
          + "may keep the Poruka identifier, but its rendered VALUE may not:\n  " + string.Join("\n  ", offenders));
    }

    private static bool NamesTheOldWord(string text) =>
        text.Contains("Порук", StringComparison.Ordinal)
        || text.Contains("Poruka", StringComparison.OrdinalIgnoreCase);
}
