// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Localization;

/// <summary>
/// The cultures the UI supports. Ukrainian is the product default — the culture an unresolved request
/// falls back to (#2909, owner decision) — while English remains the neutral <c>.resx</c> resource
/// fallback for any key a translated set is missing (epic #942). Default request-culture and resource
/// fallback are distinct concerns: a uk request resolves the <c>.uk.resx</c> set and only drops to the
/// neutral English resource per missing key. Adding a language is a one-line change here plus its
/// <c>.resx</c> set — the localization wiring is culture-agnostic.
/// </summary>
internal static class SupportedCultures
{
    public const string Default = "uk";

    public static readonly IReadOnlyList<string> Codes = ["en", "uk"];
}
