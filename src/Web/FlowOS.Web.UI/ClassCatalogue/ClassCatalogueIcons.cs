// SPDX-License-Identifier: Apache-2.0
using Microsoft.AspNetCore.Components;

namespace FlowOS.Web.ClassCatalogue;

/// <summary>The glyphs of the class catalogue's boards (D52-C16).</summary>
public static class ClassCatalogueIcons
{
    public static readonly MarkupString Shelter = Svg("<path d=\"M12 3l8 3v6c0 4.5-3.2 7.6-8 9-4.8-1.4-8-4.5-8-9V6z\"/>");

    public static readonly MarkupString Generator = Svg("<path d=\"M13 3L5 14h6l-1 7 8-11h-6z\"/>");

    public static readonly MarkupString Calendar = Svg("<rect x=\"4\" y=\"5\" width=\"16\" height=\"15\" rx=\"2\"/><path d=\"M4 10h16M8 3v4M16 3v4\"/>");

    public static readonly MarkupString List = Svg("<path d=\"M9 7h11M9 12h11M9 17h11M4 7h.01M4 12h.01M4 17h.01\"/>");

    private static MarkupString Svg(string body) => new("<svg width=\"13\" height=\"13\" viewBox=\"0 0 24 24\" fill=\"none\" stroke=\"currentColor\" stroke-width=\"2\" stroke-linecap=\"round\" stroke-linejoin=\"round\" aria-hidden=\"true\">" + body + "</svg>");
}
