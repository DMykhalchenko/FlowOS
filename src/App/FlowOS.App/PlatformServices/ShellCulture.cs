// SPDX-License-Identifier: Apache-2.0
using System.Globalization;

namespace FlowOS.App.PlatformServices;

// net11 Л3 — the language of the app and the culture of its dates and numbers. The language is the person's saved choice, else Ukrainian: the web ignores the
// device's language on purpose (a Ukrainian-market product, English is a choice, #2909) and the app follows it. Dates and numbers follow the device
// only when it speaks the same language (its region decides the format), else they are the language's own: a Russian phone wrote «1 янв.» in a Ukrainian page (#13927). The studio's time zone is StudioTime's and does not come from either.
internal sealed class ShellCulture(IShellKeyValueStore store)
{
    public const string Default = "uk";

    private const string Key = "flowos.culture";

    // The two languages the library's resource sets carry (SupportedCultures in the host).
    public static readonly IReadOnlyList<string> Supported = ["en", "uk"];

    private CultureInfo? _device;

    public string Language => store.Get(Key) is { } saved && Supported.Contains(saved) ? saved : Default;

    // An unsupported value is dropped, never stored: the next launch must not start in a language the resources cannot answer in.
    public bool Remember(string culture)
    {
        if (!Supported.Contains(culture))
            return false;

        store.Set(Key, culture);
        return true;
    }

    // For this thread and for every thread started later. Called at the start, before anything here has replaced the device's culture.
    public void Start(CultureInfo device)
    {
        _device = device;
        Apply();
    }

    public void Apply()
    {
        var language = new CultureInfo(Language);
        var formats = _device is { } device && device.TwoLetterISOLanguageName == language.TwoLetterISOLanguageName ? device : language;

        CultureInfo.DefaultThreadCurrentUICulture = language;
        CultureInfo.DefaultThreadCurrentCulture = formats;
        CultureInfo.CurrentUICulture = language;
        CultureInfo.CurrentCulture = formats;
    }
}
