// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;
using FlowOS.Tests.Architecture.Web;

namespace FlowOS.Tests.Architecture;

// net11 П6 (#11839), plan §6.4. ASP.NET 11's AddValidation() builds its validation metadata with a source generator, and a model
// declared inside a .razor file is invisible to it: Blazor then quietly falls back to the old data-annotations path and the
// async rules and localised messages never apply. So a form model that carries validation attributes is declared in a .cs file
// (next to its page, one type per file) and the .razor only holds the markup and the handlers. Nothing is allowed to be a
// baseline entry: the ten models that were inline were moved in the same change.
public sealed class ValidatedModelsLiveInCodeGuardTests
{
    private static readonly Regex ValidationAttribute = new(
        @"^\s*\[(Required|StringLength|MaxLength|MinLength|Range|RegularExpression|EmailAddress|Phone|Compare|Url|CreditCard)\b",
        RegexOptions.Compiled | RegexOptions.CultureInvariant | RegexOptions.Multiline);

    [Fact]
    public void NoRazorFileDeclaresAModelWithValidationAttributes()
    {
        var root = FindRepoRoot();
        var web = Path.Combine(root, "src", "Web");

        var offenders = WebSources.Enumerate(web, "*.razor", SearchOption.AllDirectories)
            .Where(f => ValidationAttribute.IsMatch(File.ReadAllText(f)))
            .Select(f => Path.GetRelativePath(root, f).Replace('\\', '/'))
            .Order(StringComparer.Ordinal)
            .ToList();

        Assert.True(offenders.Count == 0,
            "A .razor file declares a model with validation attributes; move the class to a .cs file next to the page " +
            "(AddValidation() cannot see a model declared in markup, #11839): " + string.Join(", ", offenders));
    }

    [Fact]
    public void TheDetectorMatchesAnAttributeLineAndIgnoresProse()
    {
        Assert.Matches(ValidationAttribute, "    [Required(ErrorMessageResourceType = typeof(X))]\n    public string? Name { get; set; }");
        Assert.DoesNotMatch(ValidationAttribute, "<p>Поле [Required] обов'язкове</p>");
    }

    // #13801. A rule without a text of its own answers with .NET's built-in English («The Title field is required.») on every screen.
    [Fact]
    public void EveryValidationRuleOfAFormModel_NamesItsLocalisedText()
    {
        var root = FindRepoRoot();
        var rules = WebSources.Enumerate(Path.Combine(root, "src", "Web"), "*.cs", SearchOption.AllDirectories)
            .SelectMany(f => File.ReadLines(f)
                .Select((line, i) => (Line: line, At: $"{Path.GetRelativePath(root, f).Replace('\\', '/')}:{i + 1}")))
            .Where(l => ValidationAttribute.IsMatch(l.Line))
            .ToList();

        Assert.True(rules.Count >= 30, $"The scan found only {rules.Count} rules: it is not reading the form models.");

        var offenders = rules.Where(r => !r.Line.Contains("ErrorMessageResourceName", StringComparison.Ordinal)).Select(r => r.At).ToList();

        Assert.True(offenders.Count == 0,
            "A validation rule has no text from ValidationMessages, so a person reads .NET's English default (#13801): " + string.Join(", ", offenders));
    }

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln not found above the test assembly.");
    }
}
