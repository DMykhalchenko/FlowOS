// SPDX-License-Identifier: Apache-2.0
using System.Globalization;

namespace FlowOS.Tests.Component;

// Pins CurrentUICulture for one test and restores it on dispose. A test that asserts localized copy
// must say which culture it means: left ambient, it measures whichever culture the machine running it
// happens to have, and the same assertion is green on one node and red on another (#5892).
internal sealed class UiCultureScope : IDisposable
{
    private readonly CultureInfo _previous;

    private UiCultureScope(string culture)
    {
        _previous = CultureInfo.CurrentUICulture;
        CultureInfo.CurrentUICulture = new CultureInfo(culture);
    }

    public static UiCultureScope Use(string culture) => new(culture);

    public void Dispose() => CultureInfo.CurrentUICulture = _previous;
}
