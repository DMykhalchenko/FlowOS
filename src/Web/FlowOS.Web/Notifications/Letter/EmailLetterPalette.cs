// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Notifications.Letter;

/// <summary>
/// Every colour the letter can carry, as a LITERAL hex string, twice — once for light and once for dark.
/// </summary>
/// <remarks>
/// <para><b>No CSS custom properties, and this is not a style preference.</b> Outlook's Word engine
/// resolves `var()` to nothing and renders the element UNSTYLED — a white-on-white letter, not a degraded
/// one. So the value is written into the markup, and written a second time in the dark media block.</para>
///
/// <para>Values are the `radzen-theme.css` literals, which `design-tokens.md` itself names as the source of
/// truth where the two disagree. <see cref="RoseInkLight"/> / <see cref="RoseInkDark"/> is exactly such a
/// case: the doc still lists `#a3452e` / `#cf7d68`, which the CSS's own comment records as the values that
/// FAILED AA and forced the retune (4.01:1 and 3.98:1 measured). Taking the token doc at face value would
/// have shipped a letter in a rejected value in both themes — tracked as #4131.</para>
/// </remarks>
internal static class EmailLetterPalette
{
    // The page behind the letter, and the letter's own plane. Zone separation is a tone step, never a line
    // (canon §0 law 2) — and a solid `bgcolor` is the single most portable thing in HTML email, which is
    // why this law survives into the foreign surface intact while "lines, not boxes" survives only by half.
    internal const string PaperDeepLight = "#dccdb2";
    internal const string PaperDeepDark = "#12100c";
    internal const string PaperLight = "#e8ddc8";
    internal const string PaperDark = "#181712";
    internal const string Paper1Light = "#eee5d3";
    internal const string Paper1Dark = "#201d17";

    // Ink ladder. --sumi-4 is absent on purpose: at 1.78:1 it clears nothing and must never carry text
    // (design-tokens.md #3571). --sumi-3 is the muted rung that DOES.
    internal const string SumiLight = "#2a2620";
    internal const string SumiDark = "#ebe2cf";
    internal const string Sumi2Light = "#574f43";
    internal const string Sumi2Dark = "#aea48c";
    internal const string Sumi3Light = "#6a6153";
    internal const string Sumi3Dark = "#9a917f";

    internal const string LineLight = "rgba(42,38,32,.10)";
    internal const string LineDark = "rgba(235,226,207,.08)";

    internal const string TakeInkLight = "#495e30";
    internal const string TakeInkDark = "#95af71";
    internal const string WaveInkLight = "#425669";
    internal const string WaveInkDark = "#96a9bc";
    internal const string OuchreInkLight = "#7e4e23";
    internal const string OuchreInkDark = "#d19a60";
    internal const string RoseInkLight = "#903d29";
    internal const string RoseInkDark = "#d58c79";

    // NOT `--take`. Behind --ink-on-take text, plain --take is 3.7:1 in light and fails AA as a button fill;
    // --take-dark clears 4.5:1 in both themes (#3393, design-tokens.md → Added tokens). The one fill in the
    // entire design system, and the one law email breaks.
    internal const string TakeDarkLight = "#4f6a33";
    internal const string TakeDarkDark = "#9bb872";

    /// The sanctioned pair for text on <see cref="TakeDarkLight"/> / <see cref="TakeDarkDark"/>. The same
    /// value in both themes, which is why it has no Light/Dark split.
    internal const string InkOnTake = "#181712";

    /// The light theme's button is the darker green (#7519: --take-hi #4f6a33), which dark ink no longer clears —
    /// it takes the page's own --cta-ink. Dark mode keeps <see cref="InkOnTake"/> on the lighter fill.
    internal const string InkOnTakeLightTheme = "#f9f5ee";

    /// <summary>The mood's accent ink — the ONLY thing it colours is the rule and the eyebrow.</summary>
    /// <remarks>
    /// A rationing, not an omission. §0's contrast floor says decoration may dissolve and content always
    /// holds full contrast; a mood expressed by tinting the prose would trade the reader's ability to read
    /// the letter for the writer's ability to signal a category.
    /// </remarks>
    internal static (string Light, string Dark) Accent(EmailLetterMood mood) => mood switch
    {
        EmailLetterMood.Key or EmailLetterMood.Settled => (TakeInkLight, TakeInkDark),
        EmailLetterMood.Movement => (WaveInkLight, WaveInkDark),
        EmailLetterMood.Window or EmailLetterMood.Queue => (OuchreInkLight, OuchreInkDark),
        EmailLetterMood.Refusal => (RoseInkLight, RoseInkDark),
        _ => throw new InvalidOperationException("notification.email_letter_unknown_mood"),
    };

    /// <summary>
    /// The accent's short name, used to build the class the dark block overrides (`fl-ink-take`,
    /// `fl-rule-wave`, …). Named after the INK rather than the mood, so the two moods that share an ink
    /// share a class instead of duplicating a rule.
    /// </summary>
    internal static string AccentClass(EmailLetterMood mood) => mood switch
    {
        EmailLetterMood.Key or EmailLetterMood.Settled => "take",
        EmailLetterMood.Movement => "wave",
        EmailLetterMood.Window or EmailLetterMood.Queue => "ouchre",
        EmailLetterMood.Refusal => "rose",
        _ => throw new InvalidOperationException("notification.email_letter_unknown_mood"),
    };

    // Named first and WILL NOT LOAD. Gmail's web client, Outlook desktop and most of the rest block or
    // ignore webfonts, so the letter declares the washi stack and accepts the fallback rather than shipping
    // an @font-face that works in two clients and adds weight in twenty. Georgia is present nearly
    // everywhere and is tonally close enough that the letter still reads as ours.
    internal const string SerifStack = "'Cormorant Garamond', Georgia, serif";
    internal const string SansStack = "'Golos Text', system-ui, -apple-system, 'Segoe UI', sans-serif";
    internal const string NumericStack = "'Golos Text', system-ui, sans-serif";
}
