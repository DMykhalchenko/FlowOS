// SPDX-License-Identifier: Apache-2.0
using System.Globalization;

namespace FlowOS.App.PlatformServices;

// net11 Л3 — the language of the app and the culture of its dates and numbers. The language is the person's saved choice, else Ukrainian: the web ignores the
// device's language on purpose (a Ukrainian-market product, English is a choice, #2909) and the app follows it. The culture of dates and numbers is the device's own,
// as the plan says; the studio's time zone is StudioTime's and does not come from either.
internal sealed class ShellCulture(IShellKeyValueStore store)
{
    public const string Default = "uk";

    private const string Key = "flowos.culture";

    // The two languages the library's resource sets carry (SupportedCultures in the host).
    public static readonly IReadOnlyList<string> Supported = ["en", "uk"];

    public string Language => store.Get(Key) is { } saved && Supported.Contains(saved) ? saved : Default;

    // An unsupported value is dropped, never stored: the next launch must not start in a language the resources cannot answer in.
    public bool Remember(string culture)
    {
        if (!Supported.Contains(culture))
            return false;

        store.Set(Key, culture);
        return true;
    }

    // Applies the language to the interface and the device's culture to dates and numbers, for this thread and for every thread started later.
    public void Apply(CultureInfo device)
    {
        var language = new CultureInfo(Language);

        CultureInfo.DefaultThreadCurrentUICulture = language;
        CultureInfo.DefaultThreadCurrentCulture = device;
        CultureInfo.CurrentUICulture = language;
        CultureInfo.CurrentCulture = device;
    }
}
