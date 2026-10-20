using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// D45-V6 (#7649): «Введённое никогда не стирается — ни при ошибке поля, ни при ошибке сервера.» What the person typed lives in the form's model, so a
/// form can only lose it by REPLACING that model. This guard holds the property every form has today: a page that carries an <c>EditForm</c> either
/// declares its model <c>readonly</c> (it cannot be replaced) or replaces it only inside a method named <c>Cancel…</c>, <c>Reset…</c> or
/// <c>Clear…</c> — the deliberate gestures of a person who chose to start over — and never from the error path of a submit.
///
/// It does NOT prove the box keeps its text on screen (that is the per-keystroke round-trip rule FlowLineField carries) and it is heuristic by
/// design: it reads the source, not the runtime. It exists so that a future form which writes <c>_model = new()</c> in a <c>catch</c> fails the
/// build instead of the person's typing. The 15 forms measured on 2026-10-20 were all clean: 14 declare the model <c>readonly</c>, and the one
/// replacement — <c>FlowClientPicker.CancelInlineCreate</c> — is a Cancel.
/// </summary>
public sealed partial class FormModelSurvivesServerErrorGuardTests
{
    [Fact]
    public void NoFormReplacesItsModel_OutsideACancelResetOrClearGesture()
    {
        var offenders = FormFiles().SelectMany(f => Offenders(ToRelative(f), File.ReadAllText(f))).ToArray();

        Assert.True(
            offenders.Length == 0,
            "D45-V6: what the person typed must not be erased by a failure. A form that carries an EditForm replaces its model only in a method named "
            + $"Cancel…/Reset…/Clear… — never from a submit's error path. Offenders:{Environment.NewLine}"
            + string.Join(Environment.NewLine, offenders));
    }

    // The scanner has to be able to answer «yes» as well as «no»: a scan that never found a form would pass identically.
    [Fact]
    public void TheScanFindsTheFormsItIsMeantToGuard()
    {
        var forms = FormFiles().ToArray();

        Assert.True(forms.Length >= 12, $"expected at least the 15 forms measured on 2026-10-20, found {forms.Length} — did the scan stop looking?");
        Assert.Contains(forms, f => f.EndsWith("CreateMembershipPlanPage.razor", StringComparison.Ordinal));
        Assert.Contains(forms, f => f.EndsWith("FlowClientPicker.razor", StringComparison.Ordinal));
    }

    [Fact]
    public void Scanner_FlagsAReplacementInAnErrorPath_AndOnlyThat()
    {
        const string source = """
            <EditForm Model="_model" OnValidSubmit="SubmitAsync"></EditForm>
            @code {
                private readonly Plan _model = new();
                private Draft _draft = new();

                private async Task SubmitAsync()
                {
                    try { await Save(); }
                    catch (InvalidOperationException ex)
                    {
                        _draft = new Draft();
                    }
                }

                private void CancelEditing()
                {
                    _draft = new Draft();
                }

                private void ResetForm()
                {
                    _draft = new Draft();
                }
            }
            """;

        var found = Offenders("planted.razor", source).ToArray();

        Assert.True(found.Length == 1, $"expected exactly the replacement in SubmitAsync, got: {string.Join(" | ", found)}");
        Assert.Contains("SubmitAsync", found[0], StringComparison.Ordinal);
    }

    [Fact]
    public void Scanner_IgnoresAFileThatCarriesNoEditForm()
    {
        const string source = """
            @* not a form — only mentions <EditForm> in prose *@
            @code {
                private Draft _draft = new();
                private async Task SubmitAsync() { _draft = new Draft(); }
            }
            """;

        Assert.Empty(Offenders("planted.razor", source));
    }

    /// <summary>
    /// A replacement is an assignment <c>_…odel = new …</c> or <c>_…draft = new …</c> that is not the field's own declaration, found inside a method
    /// whose name is not Cancel…/Reset…/Clear…. The model fields are the ones named <c>_…model</c>/<c>_…Model</c> and the draft-like ones the
    /// pages use — a field that holds typed input.
    /// </summary>
    private static IEnumerable<string> Offenders(string relativePath, string source)
    {
        if (!EditFormTag().IsMatch(source))
            yield break;

        var lines = source.Split('\n');
        for (var i = 0; i < lines.Length; i++)
        {
            var line = lines[i];
            if (!ModelReplacement().IsMatch(line) || FieldDeclaration().IsMatch(line))
                continue;

            var method = EnclosingMethod(lines, i);
            if (method is not null && AllowedGesture().IsMatch(method))
                continue;

            yield return $"{relativePath}:{i + 1} (in {method ?? "no method"}): {line.Trim()}";
        }
    }

    private static string? EnclosingMethod(string[] lines, int index)
    {
        for (var i = index; i >= 0; i--)
        {
            var match = MethodSignature().Match(lines[i]);
            if (match.Success)
                return match.Groups["name"].Value;
        }

        return null;
    }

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

    // A real <EditForm …> element at the start of a line — not the word in a comment.
    [GeneratedRegex(@"^\s*<EditForm\b", RegexOptions.Multiline)]
    private static partial Regex EditFormTag();

    // `_model = new`, `_createModel = new`, `_draft = new` — the fields that hold what was typed.
    [GeneratedRegex(@"\b_\w*([Mm]odel|[Dd]raft)\s*=\s*new\b")]
    private static partial Regex ModelReplacement();

    // `private readonly Foo _model = new();` / `private Foo _draft = new();` — the field's own initializer, not a replacement.
    [GeneratedRegex(@"^\s*(private|protected|internal)\s+(readonly\s+)?[\w<>?.,\[\]]+\s+_\w+\s*=")]
    private static partial Regex FieldDeclaration();

    [GeneratedRegex(@"^\s*(private|public|protected|internal)\s+(static\s+)?(async\s+)?[\w<>?.,\[\]]+\s+(?<name>\w+)\s*\(")]
    private static partial Regex MethodSignature();

    [GeneratedRegex(@"^(Cancel|Reset|Clear)")]
    private static partial Regex AllowedGesture();
}
