namespace FlowOS.Web.Localization;

/// <summary>
/// The cultures the UI supports. English is the default and the resource fallback; Ukrainian is the
/// first-class second language (epic #942). Adding a language is a one-line change here plus its
/// <c>.resx</c> set — the localization wiring is culture-agnostic.
/// </summary>
internal static class SupportedCultures
{
    public const string Default = "en";

    public static readonly IReadOnlyList<string> Codes = ["en", "uk"];
}
