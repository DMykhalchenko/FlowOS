// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Presentation;

// DEC-341 — the entry-point mark rides in the UTM fields (utm_source = the point, utm_medium = flowos), so the
// first touch of a booking says where the visitor came in and AttributionInfo needs no new field.
public static class EntryPointLinks
{
    public const string Medium = "flowos";

    // The six points of D43-S1. A booking inside the `/embed` frame is `widget` (the classifier's Widget channel); `button` waits for a plain
    // «Записатися» link without the loader (D43-B1) and `tg` for the first Telegram link to /s — no bot message or Mini App screen links there.
    public const string Qr = "qr";
    public const string Button = "button";
    public const string Widget = "widget";
    public const string Maps = "maps";
    public const string Telegram = "tg";
    public const string Link = "link";

    // #10874 — the platforms a space pastes its link into, beside the map card (`maps`, DEC-343).
    public const string Facebook = "facebook";
    public const string Instagram = "instagram";
    public const string Visicom = "visicom";

    // #14115 — the link put on the sticker of a story. A story goes to Instagram or to Facebook and the product cannot know which, so the mark names the story.
    public const string Story = "story";

    public static string SpaceLink(string origin, string slug, string mark) =>
        $"{origin}/s/{Uri.EscapeDataString(slug)}?{Marks(mark)}";

    /// <summary>The teacher's own page, for the link in a bio (#10874).</summary>
    public static string TeacherLink(string origin, string slug, string mark) =>
        $"{origin}/p/{Uri.EscapeDataString(slug)}?{Marks(mark)}";

    public static string ClassLink(string origin, string slug, Guid slotId, string mark) =>
        $"{origin}/s/{Uri.EscapeDataString(slug)}/book/{slotId}?{Marks(mark)}";

    /// <summary>Any address the product hands out (a relative path included), with the mark appended after what its query already holds.</summary>
    public static string Mark(string url, string mark) =>
        url + (url.Contains('?', StringComparison.Ordinal) ? "&" : "?") + Marks(mark);

    /// <summary>
    /// DEC-341 item 2 — the owner's own UTM wins and the mark fills only what is empty. The mark is the pair (point, flowos), so it is
    /// put in only when no source was given: a source the owner chose is never labelled ours, and a medium they chose is kept.
    /// </summary>
    public static (string Source, string? Medium) FillEmpty(string? source, string? medium, string mark) =>
        string.IsNullOrWhiteSpace(source)
            ? (mark, string.IsNullOrWhiteSpace(medium) ? Medium : medium)
            : (source, medium);

    /// <summary>
    /// #13717 — a page that redirects while it is prerendered is gone before attribution.js can read its address, so the visit's five utm_*
    /// go on the next one. Copied as they stand, in order: of a repeated parameter the script takes the last, the owner's own (DEC-341).
    /// </summary>
    public static string CarryUtm(string url, string fromUri)
    {
        var utm = new Uri(fromUri).Query.TrimStart('?').Split('&')
            .Where(pair => UtmParameters.Contains(pair.Split('=')[0], StringComparer.Ordinal));
        var carried = string.Join('&', utm);
        return carried.Length == 0 ? url : url + (url.Contains('?', StringComparison.Ordinal) ? "&" : "?") + carried;
    }

    private static readonly string[] UtmParameters = ["utm_source", "utm_medium", "utm_campaign", "utm_term", "utm_content"];

    private static string Marks(string mark) => $"utm_source={mark}&utm_medium={Medium}";
}
