using System.Reflection;
using System.Text.RegularExpressions;
using Microsoft.AspNetCore.Components;

namespace FlowOS.Tests.Architecture.Web;

/// <summary>
/// #2658 — THE QUIETEST BUG IN BLAZOR, AND IT KILLED THE GALLERY.
///
/// Razor treats a quoted attribute value differently depending on the parameter's TYPE:
///
///   Items="_items"       → a C# EXPRESSION (the parameter is not a string), so it binds the field. Correct.
///   Removing="_removing" → a STRING LITERAL (the parameter IS a string), so it passes the seven characters
///                          `_removing`. Not the field. The text.
///
/// `ProfileGalleryEditBody` did exactly that. `Gallery.IsAddDisabled` is `Uploading || Removing is not null`,
/// and `Removing` was therefore ALWAYS the non-null string "_removing" — so «Додати фото» rendered disabled,
/// permanently, from the day it shipped. A practitioner could never add a photo to their gallery.
///
/// Nothing catches this. It compiles, the tests pass, and the button is *there* — it just cannot be pressed.
/// It took reading the live DOM (`data-dbg-removing="_removing"`) to see it, because the name of the field and
/// the value of the string are the same characters, and the page looks completely normal.
///
/// So: for every `Param="_field"` in a .razor file, if that component's `Param` is a string, the field name is
/// being passed as text. It is never what anyone meant.
/// </summary>
public sealed class RazorStringParameterLiteralGuardTests
{
    private static readonly string WebRoot = Path.Combine(FindRepoRoot(), "src", "Web", "FlowOS.Web");

    // A whole component tag: <Name ...attributes...> — matched so an attribute is checked against the
    // parameter of the component it is actually ON. Checking the attribute name against *any* component's
    // parameters produced a false positive immediately (FlowCalendar.Role is an enum; AuthDock.Role is a
    // string), and a guard that cries wolf gets switched off.
    private static readonly Regex ComponentTag =
        new(@"<(?<name>[A-Z][A-Za-z0-9]*)(?<attrs>(?:[^<>""]|""[^""]*"")*?)/?>", RegexOptions.Compiled | RegexOptions.Singleline);

    // Attr="_something" — a quoted value that is exactly a private-field-looking identifier. Preceded by
    // whitespace so `@bind-Value="_x"` (which Razor binds correctly) is not flagged.
    private static readonly Regex FieldLikeLiteral =
        new(@"(?<=\s)(?<attr>[A-Z][A-Za-z0-9]*)\s*=\s*""(?<value>_[A-Za-z0-9_]+)""", RegexOptions.Compiled);

    [Fact]
    public void NoStringParameter_IsHandedTheNameOfAFieldInsteadOfItsValue()
    {
        var stringParametersByComponent = StringParametersByComponent();
        Assert.True(stringParametersByComponent.Count > 0,
            "Found no components with string parameters — the guard is scanning nothing.");

        var offenders = new List<string>();

        foreach (var file in WebSources.Enumerate(WebRoot, "*.razor", SearchOption.AllDirectories))
        {
            foreach (Match tag in ComponentTag.Matches(File.ReadAllText(file)))
            {
                if (!stringParametersByComponent.TryGetValue(tag.Groups["name"].Value, out var stringParams))
                    continue;

                foreach (Match m in FieldLikeLiteral.Matches(tag.Groups["attrs"].Value))
                {
                    var attr = m.Groups["attr"].Value;
                    if (!stringParams.Contains(attr))
                        continue;

                    var value = m.Groups["value"].Value;
                    offenders.Add(
                        $"  - {Path.GetRelativePath(WebRoot, file)}: <{tag.Groups["name"].Value} {attr}=\"{value}\"> "
                        + $"passes the TEXT \"{value}\", not the field. Write {attr}=\"@{value}\".");
                }
            }
        }

        Assert.True(offenders.Count == 0,
            "A string component parameter is being handed the NAME of a field instead of its value (#2658). "
            + "Razor takes a quoted value literally when the parameter is a string — this compiles, passes every "
            + "test, and silently ships a control that can never work:"
            + Environment.NewLine
            + string.Join(Environment.NewLine, offenders));
    }

    /// #2666 — A RAZOR COMMENT INSIDE A COMPONENT'S ATTRIBUTE LIST BECOMES A PARAMETER NAME.
    ///
    /// Write this, meaning to explain the attribute beneath it:
    ///
    ///   &lt;Profile OwnEditable="true"
    ///            @* why this matters *@
    ///            OnAvatarSelected="Handle" /&gt;
    ///
    /// and Razor does not treat `@* … *@` as a comment there — it reads the whole block as an ATTRIBUTE, and
    /// the component is handed a parameter literally named «@* why this matters *@». It compiles. Every test
    /// passes. It throws at RENDER — `does not have a property matching the name '@* …'` — so the page dies in
    /// the ErrorBoundary and nothing before that moment says a word.
    ///
    /// I did exactly this while fixing #2666, and the build was clean. The live page caught it. Put the comment
    /// ABOVE the tag.
    [Fact]
    public void NoRazorComment_SitsInsideAComponentsAttributeList()
    {
        var offenders = new List<string>();

        foreach (var file in WebSources.Enumerate(WebRoot, "*.razor", SearchOption.AllDirectories))
        {
            foreach (Match tag in ComponentTag.Matches(File.ReadAllText(file)))
            {
                if (!tag.Groups["attrs"].Value.Contains("@*", StringComparison.Ordinal))
                    continue;

                offenders.Add(
                    $"  - {Path.GetRelativePath(WebRoot, file)}: <{tag.Groups["name"].Value} …> has a `@* … *@` "
                    + "among its attributes — Razor reads it as a PARAMETER NAME. Move the comment above the tag.");
            }
        }

        Assert.True(offenders.Count == 0,
            "A Razor comment is sitting inside a component's attribute list (#2666). It is not a comment there: "
            + "it becomes an attribute name, compiles clean, and throws when the component renders:"
            + Environment.NewLine
            + string.Join(Environment.NewLine, offenders));
    }

    // component name → its parameters of type string. Per component, because the same parameter NAME can be a
    // string on one and an enum on another (Role, on AuthDock and FlowCalendar).
    private static Dictionary<string, HashSet<string>> StringParametersByComponent()
    {
        // Both halves of the Web (#11831). typeof a moved type would name only the library and leave the host unread.
        System.Reflection.Assembly[] assemblies = [typeof(Program).Assembly, FlowOS.Web.UI.UiAssembly.Assembly];
        Assert.All(assemblies, a => Assert.Contains(a.GetTypes(), t => typeof(IComponent).IsAssignableFrom(t) && !t.IsAbstract));

        return assemblies
            .SelectMany(a => a.GetTypes())
            .Where(t => typeof(IComponent).IsAssignableFrom(t) && t is { IsAbstract: false })
            .Select(t => (
                Name: t.Name,
                Params: t.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                    .Where(p => p.GetCustomAttribute<ParameterAttribute>() is not null)
                    .Where(p => p.PropertyType == typeof(string))
                    .Select(p => p.Name)
                    .ToHashSet(StringComparer.Ordinal)))
            .Where(x => x.Params.Count > 0)
            .GroupBy(x => x.Name, StringComparer.Ordinal)
            .ToDictionary(g => g.Key, g => g.First().Params, StringComparer.Ordinal);
    }

    private static string FindRepoRoot()
    {
        var envRoot = Environment.GetEnvironmentVariable("REPO_ROOT");
        if (envRoot is not null && File.Exists(Path.Combine(envRoot, "FlowOS.sln")))
            return envRoot;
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
