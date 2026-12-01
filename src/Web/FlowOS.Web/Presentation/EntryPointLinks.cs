// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Presentation;

// DEC-341 — the entry-point mark rides in the UTM fields (utm_source = the point, utm_medium = flowos), so the
// first touch of a booking says where the visitor came in and AttributionInfo needs no new field.
public static class EntryPointLinks
{
    public const string Medium = "flowos";
    public const string Qr = "qr";

    public static string SpaceLink(string origin, string slug, string mark) =>
        $"{origin}/s/{Uri.EscapeDataString(slug)}?{Marks(mark)}";

    public static string ClassLink(string origin, string slug, Guid slotId, string mark) =>
        $"{origin}/s/{Uri.EscapeDataString(slug)}/book/{slotId}?{Marks(mark)}";

    private static string Marks(string mark) => $"utm_source={mark}&utm_medium={Medium}";
}
