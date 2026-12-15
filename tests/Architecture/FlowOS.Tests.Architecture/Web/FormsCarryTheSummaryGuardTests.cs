using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// D45-V3 (#7649): a submit with errors focuses the first invalid field and, from two, a summary names them — but only on a form that carries
/// <c>FlowFormSummary</c>. A control joins the summary by registering (<c>FlowLineField</c>, <c>FlowTextarea</c> and <c>FlowDateTimeField</c> do); one that does not — a
/// checkbox, a picker, a date-time field — is simply not named. So the rule this guard holds is the one that can be held without a design for those
/// controls: a page whose form is built ONLY from registering controls must carry the summary, or its first error never takes the focus. A form that
/// also holds an unregistered control (one with a validated value of its own) is left out on purpose (the summary would count fewer fields than the form has errors) until that control
/// registers; the day it does, remove it from <see cref="UnregisteredControl"/> and this guard asks for the summary on the forms that use it.
/// Heuristic by design: it reads the source, not the runtime.
/// </summary>
public sealed partial class FormsCarryTheSummaryGuardTests
{
    [Fact]
    public void AFormBuiltOnlyFromRegisteringControls_CarriesTheSummary()
    {
        var offenders = FormFiles()
            .Select(f => (Path: f, Source: File.ReadAllText(f)))
            .Where(f => Offends(f.Source))
            .Select(f => ToRelative(f.Path))
            .ToArray();

        Assert.True(
            offenders.Length == 0,
            "D45-V3: a form whose fields all register with the form summary must carry <FlowFormSummary /> (inside the EditForm, after the validator), "
            + $"or a failed submit never moves the focus to the first invalid field. Offenders:{Environment.NewLine}"
            + string.Join(Environment.NewLine, offenders));
    }

    // The scan has to be able to answer «yes» as well as «no»: one that found no adopter would pass identically.
    [Fact]
    public void TheScanFindsTheFormsItIsMeantToGuard()
    {
        var withSummary = FormFiles().Where(f => SummaryTag().IsMatch(File.ReadAllText(f))).ToArray();

        Assert.True(withSummary.Length >= 7, $"expected at least the 7 forms that carry the summary on 2026-10-20, found {withSummary.Length}");
        Assert.Contains(withSummary, f => f.EndsWith("CreateMembershipPlanPage.razor", StringComparison.Ordinal));
    }

    [Fact]
    public void Scanner_FlagsARegisteringOnlyFormWithoutTheSummary()
    {
        const string source = """
            <EditForm EditContext="_editContext">
                <DataAnnotationsValidator />
                <FlowLineField Label="A" />
                <FlowTextarea Label="B" />
            </EditForm>
            """;

        Assert.True(Offends(source));
    }

    [Fact]
    public void Scanner_IgnoresAFormThatCarriesTheSummary()
    {
        const string source = """
            <EditForm EditContext="_editContext">
                <DataAnnotationsValidator />
                <FlowFormSummary />
                <FlowLineField Label="A" />
            </EditForm>
            """;

        Assert.False(Offends(source));
    }

    [Fact]
    public void Scanner_IgnoresAFormThatHoldsAnUnregisteredControl()
    {
        const string source = """
            <EditForm EditContext="_editContext">
                <FlowLineField Label="A" />
                <OptionPicker TValue="string" />
            </EditForm>
            """;

        Assert.False(Offends(source));
    }

    [Fact]
    public void Scanner_FlagsARegisteringFormThatHoldsOnlyACheckboxOrAnOgImagePicker()
    {
        const string source = """
            <EditForm EditContext="_editContext">
                <FlowLineField Label="A" />
                <FlowCheckbox Label="I agree" />
                <OgImagePicker />
            </EditForm>
            """;

        Assert.True(Offends(source));
    }

    [Fact]
    public void Scanner_IgnoresAFormWithNoRegisteringControl()
    {
        const string source = """
            <EditForm EditContext="_editContext">
                <OptionPicker TValue="string" />
            </EditForm>
            """;

        Assert.False(Offends(source));
    }

    private static bool Offends(string source) =>
        EditFormTag().IsMatch(source)
        && RegisteringControl().IsMatch(source)
        && !UnregisteredControl().IsMatch(source)
        && !SummaryTag().IsMatch(source);

    [GeneratedRegex(@"<EditForm\b")]
    private static partial Regex EditFormTag();

    [GeneratedRegex(@"<FlowFormSummary\b")]
    private static partial Regex SummaryTag();

    [GeneratedRegex(@"<(FlowLineField|FlowTextarea|FlowDateTimeField)\b")]
    private static partial Regex RegisteringControl();

    // Every control a form can hold that is NOT a registrant: OptionPicker, the time field, every picker, a segmented control, an InputX of the framework.
    // A new control type on a form is unregistered until it joins the registry, which is the safe default.
    //
    // Two are not on the list because they hold no validated value of their own (#8110): FlowCheckbox is a plain Value/ValueChanged well with no
    // FieldIdentifier (the slug-change acknowledgement is a page flag, not a model field), and OgImagePicker writes a field whose own FlowLineField
    // already registers. A form holding only these and registering controls has every error it can show named by the summary.
    [GeneratedRegex(@"<(OptionPicker|FlowTimeField|FlowSegmented|DisciplineMultiSelect|AddressMapPicker|Flow\w*Picker|Input\w+)\b")]
    private static partial Regex UnregisteredControl();

    private static IEnumerable<string> FormFiles() =>
        Directory.EnumerateFiles(Path.Combine(FindRepoRoot(), "src", "Web"), "*.razor", SearchOption.AllDirectories)
            .Where(path => !path.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}")
                        && !path.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}"))
            .Where(path => EditFormTag().IsMatch(File.ReadAllText(path)));

    private static string ToRelative(string path) =>
        Path.GetRelativePath(FindRepoRoot(), path).Replace('\\', '/');

    private static string FindRepoRoot()
    {
        var current = AppContext.BaseDirectory;
        while (!string.IsNullOrWhiteSpace(current))
        {
            if (File.Exists(Path.Combine(current, "FlowOS.sln")))
                return current;

            current = Directory.GetParent(current)?.FullName ?? string.Empty;
        }

        throw new InvalidOperationException("Could not locate repository root containing FlowOS.sln.");
    }
}
