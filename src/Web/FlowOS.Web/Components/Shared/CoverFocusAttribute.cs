// SPDX-License-Identifier: Apache-2.0
using System.Globalization;

namespace FlowOS.Web.Components.Shared;

/// <summary>
/// D52-G1, DEC-424 — the value of `data-cover-focus` that `js/cover-focus.js` turns into an `object-position`: «x,y» with a dot, whatever the
/// culture of the circuit. Null when the cover has no point of its own to say (the centre is the browser's default), so no attribute is drawn.
/// </summary>
public static class CoverFocusAttribute
{
    public static string? Format(double? x, double? y)
    {
        if (x is not { } px || y is not { } py || !double.IsFinite(px) || !double.IsFinite(py))
            return null;

        // The centre is what a cover-fitted image does anyway: no attribute, no script work.
        if (px == 0.5 && py == 0.5)
            return null;

        return string.Create(CultureInfo.InvariantCulture, $"{Math.Clamp(px, 0, 1):0.####},{Math.Clamp(py, 0, 1):0.####}");
    }
}
