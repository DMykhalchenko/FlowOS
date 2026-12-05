// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Net;
using System.Text;

namespace FlowOS.Web.Notifications.Letter;

/// <summary>
/// The one shell-building method (#4124). Every outbound FlowOS letter is this markup with a different mood
/// and a different block set — docs/ui/components/EmailLetter/spec.md, component-canon.md §14.
/// </summary>
/// <remarks>
/// <para><b>Why this is a string builder and not a `.razor` component.</b> Two symmetric mistakes are
/// available here and the spec names both. Writing it as a Blazor component to "reuse app styling" would put
/// it under our CSP and our stylesheet, neither of which reaches a mail client; extending
/// `InlineStyleCspGuardTests` (canon §11) over this file would forbid the inline styles that are the only
/// thing guaranteed to ARRIVE in a mail client. The guard scans `src/Web/FlowOS.Web/Components/**`, which is
/// `.razor` surfaces served to a browser under our own `style-src 'self'`. This template is a string composed
/// server-side and rendered under no CSP of ours, and it is deliberately outside that folder.</para>
///
/// <para><b>Why tables.</b> Outlook 2016–2021 renders through Word, which supports neither flexbox nor grid.
/// `role="presentation"` keeps the layout tables out of screen-reader table semantics; the fact block is the
/// one REAL table and keeps its own, with `&lt;th scope="row"&gt;` on the labels.</para>
///
/// <para><b>The single `&lt;style&gt;` element is the one sanctioned exception to inline-only</b>, and it is
/// why the light palette must be the inline default: Gmail's web client strips `&lt;head&gt;` CSS in some
/// forwarding paths and Outlook.com rewrites colours outright. A letter that survives inversion legibly is
/// the goal; one that pixel-matches in twenty clients is not achievable, and chasing it produces the
/// hack-stacked markup this design exists to avoid.</para>
/// </remarks>
internal static class EmailLetterRenderer
{
    private const int ContentWidth = 600;
    private const string SidePadding = "40px";
    private const string SidePaddingNarrow = "20px";

    internal static string Render(EmailLetterContent content)
    {
        var html = new StringBuilder(4096);

        html.Append(CultureInfo.InvariantCulture, $"""
            <!doctype html>
            <html lang="{Escape(content.Language)}">
            <head>
            <meta charset="utf-8">
            <meta name="viewport" content="width=device-width,initial-scale=1">
            <meta name="color-scheme" content="light dark">
            <meta name="supported-color-schemes" content="light dark">
            <title>{Escape(content.Title)}</title>
            {Style}
            </head>
            <body class="fl-page" style="margin:0;padding:0;background:{EmailLetterPalette.PaperDeepLight};">
            """);

        Preheader(html, content.Preheader);

        // The outer table paints the page tone edge to edge — a `background` on <body> alone is ignored by
        // Outlook and by several webmail clients that wrap the message in a container of their own.
        html.Append(CultureInfo.InvariantCulture, $"""
            <table role="presentation" cellpadding="0" cellspacing="0" border="0" width="100%" class="fl-page" style="width:100%;background:{EmailLetterPalette.PaperDeepLight};">
            <tr><td align="center" style="padding:24px 12px;">
            <table role="presentation" cellpadding="0" cellspacing="0" border="0" width="{ContentWidth}" class="fl-plane" style="width:{ContentWidth}px;max-width:{ContentWidth}px;background:{EmailLetterPalette.PaperLight};">
            """);

        Wordmark(html, content);
        MoodRule(html, content.Mood);
        Eyebrow(html, content.Eyebrow, content.Mood, topPadding: "22px");
        Headline(html, content.Headline, fontSize: 26);
        Prose(html, content.Prose);

        if (content.Facts.Count > 0)
            FactBlock(html, content.Facts);

        foreach (var entry in content.DigestEntries)
            DigestEntry(html, entry);

        if (content.CallToAction is not null)
            CallToAction(html, content.CallToAction);

        if (!string.IsNullOrWhiteSpace(content.Postscript))
            Postscript(html, content.Postscript);

        Footer(html, content);

        html.Append("""
            </table>
            </td></tr>
            </table>
            </body>
            </html>
            """);

        return html.ToString();
    }

    // The ONLY <style> in the document, and it is CONSTANT — identical in every letter. Two queries live in
    // it: the dark override (the sanctioned exception to inline-only) and the fact block's stacking below
    // 480px, which cannot be expressed inline at all.
    //
    // All four accent inks are declared whatever the letter's mood, rather than the one it uses: a digest
    // carries entries of several moods at once, and a <style> that varied per letter would have to be
    // rebuilt to say so. Everything here restates a colour that is ALREADY inline in its light value, so a
    // client that strips this element renders the light letter — never an unstyled one.
    private static string Style { get; } = $$"""
        <style>
        @media (prefers-color-scheme: dark) {
          .fl-page { background:{{EmailLetterPalette.PaperDeepDark}} !important; }
          .fl-plane { background:{{EmailLetterPalette.PaperDark}} !important; }
          .fl-facts { background:{{EmailLetterPalette.Paper1Dark}} !important; }
          .fl-sumi { color:{{EmailLetterPalette.SumiDark}} !important; }
          .fl-sumi-2 { color:{{EmailLetterPalette.Sumi2Dark}} !important; }
          .fl-sumi-3 { color:{{EmailLetterPalette.Sumi3Dark}} !important; }
          .fl-sumi-3 a { color:{{EmailLetterPalette.Sumi3Dark}} !important; }
          .fl-hairline { background:{{EmailLetterPalette.LineDark}} !important; }
          .fl-row-top { border-top-color:{{EmailLetterPalette.LineDark}} !important; }
          .fl-ink-take { color:{{EmailLetterPalette.TakeInkDark}} !important; }
          .fl-ink-wave { color:{{EmailLetterPalette.WaveInkDark}} !important; }
          .fl-ink-ouchre { color:{{EmailLetterPalette.OuchreInkDark}} !important; }
          .fl-ink-rose { color:{{EmailLetterPalette.RoseInkDark}} !important; }
          .fl-rule-take { background:{{EmailLetterPalette.TakeInkDark}} !important; }
          .fl-rule-wave { background:{{EmailLetterPalette.WaveInkDark}} !important; }
          .fl-rule-ouchre { background:{{EmailLetterPalette.OuchreInkDark}} !important; }
          .fl-rule-rose { background:{{EmailLetterPalette.RoseInkDark}} !important; }
          .fl-cta { background:{{EmailLetterPalette.TakeDarkDark}} !important; }
          .fl-cta a { color:{{EmailLetterPalette.InkOnTake}} !important; }
          .fl-wm-light { display:none !important; }
          .fl-wm-dark { display:inline-block !important; }
        }
        @media (max-width:480px) {
          .fl-pad { padding-left:{{SidePaddingNarrow}} !important; padding-right:{{SidePaddingNarrow}} !important; }
          .fl-fact-label, .fl-fact-value { display:block !important; width:auto !important; }
          .fl-fact-label { padding-bottom:0 !important; }
          .fl-fact-value { padding-top:2px !important; border-top:0 !important; }
        }
        </style>
        """;

    // Hidden from the letter, read by the inbox. The belt-and-braces property set is what actually stays
    // hidden across clients — `display:none` alone is honoured by fewer of them than one would hope.
    private static void Preheader(StringBuilder html, string preheader) =>
        html.Append(CultureInfo.InvariantCulture, $"""
            <div style="display:none;font-size:1px;line-height:1px;max-height:0;max-width:0;opacity:0;overflow:hidden;mso-hide:all;color:{EmailLetterPalette.PaperDeepLight};">{Escape(preheader)}</div>
            """);

    // Two <img>, not one: `currentColor` cannot travel into a PNG, so the theme swap the SVG gets for free
    // is two assets toggled by the dark block. Explicit width/height because Outlook needs them, and a real
    // `alt` because the letter must be comprehensible with images disabled.
    private static void Wordmark(StringBuilder html, EmailLetterContent content) =>
        html.Append(CultureInfo.InvariantCulture, $"""
            <tr><td align="center" class="fl-pad" style="padding:34px {SidePadding} 0;">
            <img src="{Escape(content.WordmarkLightUrl)}" width="140" height="50" alt="FlowOS" class="fl-wm-light" style="display:inline-block;width:140px;height:50px;border:0;outline:none;text-decoration:none;">
            <img src="{Escape(content.WordmarkDarkUrl)}" width="140" height="50" alt="FlowOS" class="fl-wm-dark" style="display:none;width:140px;height:50px;border:0;outline:none;text-decoration:none;">
            </td></tr>
            """);

    // Full-bleed: the cell carries no horizontal padding, so the hairline runs edge to edge of the plane.
    // A static line is not a degraded alive line here — it is the CORRECT line, because nothing about a
    // letter changes while you look at it.
    private static void MoodRule(StringBuilder html, EmailLetterMood mood) =>
        html.Append(CultureInfo.InvariantCulture, $"""
            <tr><td style="padding:20px 0 0;"><div class="fl-rule-{EmailLetterPalette.AccentClass(mood)}" style="height:1px;line-height:1px;font-size:0;background:{EmailLetterPalette.Accent(mood).Light};">&nbsp;</div></td></tr>
            """);

    private static void Eyebrow(StringBuilder html, string eyebrow, EmailLetterMood mood, string topPadding) =>
        html.Append(CultureInfo.InvariantCulture, $"""
            <tr><td class="fl-pad" style="padding:{topPadding} {SidePadding} 0;">
            <p class="fl-ink-{EmailLetterPalette.AccentClass(mood)}" style="margin:0;font-family:{EmailLetterPalette.SansStack};font-size:11px;font-weight:600;letter-spacing:.14em;text-transform:uppercase;color:{EmailLetterPalette.Accent(mood).Light};">{Escape(eyebrow)}</p>
            </td></tr>
            """);

    private static void Headline(StringBuilder html, string headline, int fontSize) =>
        html.Append(CultureInfo.InvariantCulture, $"""
            <tr><td class="fl-pad" style="padding:9px {SidePadding} 0;">
            <h1 class="fl-sumi" style="margin:0;font-family:{EmailLetterPalette.SerifStack};font-size:{fontSize}px;font-weight:400;line-height:1.25;color:{EmailLetterPalette.SumiLight};">{Escape(headline)}</h1>
            </td></tr>
            """);

    private static void Prose(StringBuilder html, IReadOnlyList<EmailLetterParagraph> paragraphs)
    {
        if (paragraphs.Count == 0)
            return;

        html.Append(CultureInfo.InvariantCulture, $"""<tr><td class="fl-pad" style="padding:16px {SidePadding} 0;">""");

        for (var i = 0; i < paragraphs.Count; i++)
        {
            var margin = i == paragraphs.Count - 1 ? "0" : "0 0 12px";
            var lines = string.Join("<br>", paragraphs[i].Lines.Select(Escape));

            // 16px and never smaller — the mobile floor. The 11px eyebrow and footer are the two exceptions
            // and both are non-content chrome.
            html.Append(CultureInfo.InvariantCulture, $"""
                <p class="fl-sumi-2" style="margin:{margin};font-family:{EmailLetterPalette.SansStack};font-size:16px;line-height:1.6;color:{EmailLetterPalette.Sumi2Light};">{lines}</p>
                """);
        }

        html.Append("</td></tr>");
    }

    // A tone step, not a card and not a bordered box — law 2 holds here because solid cell backgrounds are
    // the one thing email renders reliably. The separator is BETWEEN rows only, never around the block.
    private static void FactBlock(StringBuilder html, IReadOnlyList<EmailLetterFactRow> facts)
    {
        html.Append(CultureInfo.InvariantCulture, $"""
            <tr><td class="fl-pad" style="padding:22px {SidePadding} 0;">
            <table cellpadding="0" cellspacing="0" border="0" width="100%" class="fl-facts" style="width:100%;border-collapse:collapse;background:{EmailLetterPalette.Paper1Light};">
            """);

        for (var i = 0; i < facts.Count; i++)
        {
            var fact = facts[i];
            var separator = i == 0 ? string.Empty : $"border-top:1px solid {EmailLetterPalette.LineLight};";
            var separatorClass = i == 0 ? string.Empty : " fl-row-top";

            // Prices and timestamps align on the decimal down the column. The webfont will not load in most
            // clients; `tabular-nums` on the system numeric face is the half that actually matters.
            var valueFont = fact.Kind == EmailLetterFactKind.Numeric
                ? $"font-family:{EmailLetterPalette.NumericStack};font-variant-numeric:tabular-nums;"
                : $"font-family:{EmailLetterPalette.SansStack};";

            // ВІКНО's one exception (spec § The fact block): the deadline VALUE takes the accent ink rather
            // than --sumi. fl-ink-ouchre already carries the dark override — declared once in Style for the
            // eyebrow/rule, reused here rather than duplicated.
            var valueClass = fact.Kind == EmailLetterFactKind.Deadline ? "fl-ink-ouchre" : "fl-sumi";
            var valueColor = fact.Kind == EmailLetterFactKind.Deadline
                ? EmailLetterPalette.OuchreInkLight
                : EmailLetterPalette.SumiLight;

            html.Append(CultureInfo.InvariantCulture, $"""
                <tr>
                <th scope="row" width="38%" class="fl-sumi-3 fl-fact-label{separatorClass}" style="{separator}width:38%;padding:11px 16px;text-align:left;vertical-align:baseline;font-family:{EmailLetterPalette.SansStack};font-size:13px;font-weight:400;color:{EmailLetterPalette.Sumi3Light};">{Escape(fact.Label)}</th>
                <td class="{valueClass} fl-fact-value{separatorClass}" style="{separator}padding:11px 16px;text-align:left;vertical-align:baseline;{valueFont}font-size:16px;color:{valueColor};">{Escape(fact.Value)}</td>
                </tr>
                """);
        }

        html.Append("</table></td></tr>");
    }

    // The digest is a CONTAINER, not a seventh mood: one letter, one wordmark, the digest's own headline,
    // then N entries reduced to eyebrow + subject + body. No per-entry wordmark, no per-entry fact block
    // and — the one worth stating — no per-entry CTA, because N buttons in one letter is N primary actions,
    // which §3 forbids for the reason it always does.
    private static void DigestEntry(StringBuilder html, EmailLetterDigestEntry entry)
    {
        Eyebrow(html, entry.Eyebrow, entry.Mood, topPadding: "26px");
        Headline(html, entry.Subject, fontSize: 19);
        Prose(html, entry.Prose);
    }

    // THE ONE FILL IN THE DESIGN SYSTEM. §3 says no fill, and this is the single place email breaks it:
    // §3's unfilled key works because the app supplies :hover, the sunken --key-press and the alive line,
    // and a mail client supplies none of the three. A take-coloured run of text in a letter is, to the
    // reader, a slightly green sentence — not a target, and its 48px hit area is invisible.
    //
    // The `bgcolor` ATTRIBUTE is what survives the Word engine; the inline background is for everything
    // else. `border-radius` degrades to a square there, which is accepted — a square filled cell is still
    // a button. 16px text also avoids iOS auto-zoom on the landing page after the tap.
    private static void CallToAction(StringBuilder html, EmailLetterLink cta) =>
        html.Append(CultureInfo.InvariantCulture, $"""
            <tr><td class="fl-pad" style="padding:24px {SidePadding} 0;">
            <table role="presentation" cellpadding="0" cellspacing="0" border="0"><tr>
            <td bgcolor="{EmailLetterPalette.TakeDarkLight}" class="fl-cta" style="background:{EmailLetterPalette.TakeDarkLight};border-radius:11px;">
            <a href="{Escape(cta.Url)}" style="display:inline-block;min-height:20px;padding:14px 28px;font-family:{EmailLetterPalette.SansStack};font-size:16px;font-weight:600;line-height:20px;color:{EmailLetterPalette.InkOnTakeLightTheme};text-decoration:none;">{Escape(cta.Text)}</a>
            </td></tr></table>
            </td></tr>
            """);

    private static void Postscript(StringBuilder html, string postscript) =>
        html.Append(CultureInfo.InvariantCulture, $"""
            <tr><td class="fl-pad" style="padding:22px {SidePadding} 0;">
            <p class="fl-sumi-3" style="margin:0;font-family:{EmailLetterPalette.SansStack};font-size:13px;line-height:1.6;color:{EmailLetterPalette.Sumi3Light};">{Escape(postscript)}</p>
            </td></tr>
            """);

    private static void Footer(StringBuilder html, EmailLetterContent content)
    {
        var optOut = content.OptOut is null
            ? string.Empty
            : $""" <a href="{Escape(content.OptOut.Url)}" style="color:{EmailLetterPalette.Sumi3Light};">{Escape(content.OptOut.Text)}</a>""";

        if (content.FooterAction is { } action)
            optOut = $""" <a href="{Escape(action.Url)}" style="color:{EmailLetterPalette.Sumi3Light};">{Escape(action.Text)}</a> ·{optOut}""";

        // The requisites and the policy are a second block, not a second sentence of the first: the first says WHY this letter arrived, the second
        // says WHO is behind it. A requisite line is left out when its value is not configured.
        var requisites = string.Concat(content.FooterRequisites.Select(line => $"{Escape(line)}<br>"));

        html.Append(CultureInfo.InvariantCulture, $"""
            <tr><td style="padding:26px 0 0;"><div class="fl-hairline" style="height:1px;line-height:1px;font-size:0;background:{EmailLetterPalette.LineLight};">&nbsp;</div></td></tr>
            <tr><td class="fl-pad" style="padding:16px {SidePadding} 0;">
            <p class="fl-sumi-3" style="margin:0;font-family:{EmailLetterPalette.SansStack};font-size:11px;line-height:1.7;color:{EmailLetterPalette.Sumi3Light};">{Escape(content.FooterIdentity)}<br>{Escape(content.FooterReason)}{optOut}</p>
            </td></tr>
            <tr><td class="fl-pad" style="padding:10px {SidePadding} 26px;">
            <p class="fl-sumi-3" style="margin:0;font-family:{EmailLetterPalette.SansStack};font-size:11px;line-height:1.7;color:{EmailLetterPalette.Sumi3Light};">{requisites}<a href="{Escape(content.PrivacyPolicy.Url)}" style="color:{EmailLetterPalette.Sumi3Light};">{Escape(content.PrivacyPolicy.Text)}</a></p>
            </td></tr>
            """);
    }

    private static string Escape(string value) => WebUtility.HtmlEncode(value);
}
