// SPDX-License-Identifier: Apache-2.0
using System.Text.RegularExpressions;

namespace FlowOS.Tests.Component;

// A clean-up of the list's old rows (#13632) removed `.sgl-text` with them, and every card drew its second line beside the name: no render test sees a
// missing rule, so each class the markup names must have one in the component's own stylesheet.
public sealed partial class SettingsGroupListStyleGuardTests
{
    [Fact]
    public void EveryClassOfTheMarkup_HasARule()
    {
        var path = Path.Combine(RepoRoot(), "src/Web/FlowOS.Web.UI/Components/Shared/SettingsGroupList.razor");
        var css = File.ReadAllText(path + ".css");
        var names = ClassAttribute().Matches(File.ReadAllText(path))
            .SelectMany(m => ClassName().Matches(m.Value).Select(c => c.Value))
            .Distinct(StringComparer.Ordinal)
            .ToList();

        Assert.Contains("sgl-text", names);
        Assert.DoesNotContain(names, n => !Regex.IsMatch(css, $@"\.{n}(?![\w-])"));
    }

    private static string RepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "FlowOS.sln")))
            directory = directory.Parent;
        return directory?.FullName ?? throw new InvalidOperationException("repository root not found");
    }

    [GeneratedRegex("class=\"[^\"]*\"")]
    private static partial Regex ClassAttribute();

    [GeneratedRegex("sgl-[a-z0-9]+(?:-{1,2}[a-z0-9]+)*")]
    private static partial Regex ClassName();
}
