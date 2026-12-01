// SPDX-License-Identifier: Apache-2.0
using System.Security.Cryptography;
using System.Text;

namespace FlowOS.Web.SEO.SocialCards;

/// <summary>
/// The name of a card: a hash of exactly what it shows (#7545, owner D52-X20). A changed page changes something the card shows, so it gets a new hash and a new file; an unchanged page keeps the
/// same hash and the same file — that is the definition of done of the issue, and it needs no event on any page.
/// </summary>
internal static class SocialCardKey
{
    /// <summary>Bump when the drawing changes (layout, fonts, colours): every card is then a new one and the old files are never asked for again.</summary>
    internal const int RendererVersion = 1;

    /// <summary>Hex characters of the hash in the file name — 96 bits, enough that two different cards do not meet.</summary>
    internal const int HashLength = 24;

    /// <summary>The most facts a card draws; a fourth is not on the card, so it must not change the hash.</summary>
    internal const int MaxLines = 3;

    internal static string For(SocialCardModel model)
    {
        var lines = model.Lines.Select(l => l?.Trim() ?? string.Empty).Where(l => l.Length > 0).Take(MaxLines);

        // Length-prefixed, so a title that ends the way a fact begins cannot collide with another card.
        var canonical = new StringBuilder();
        Append(canonical, "v" + RendererVersion);
        Append(canonical, ((int)model.Kind).ToString(System.Globalization.CultureInfo.InvariantCulture));
        Append(canonical, model.Eyebrow?.Trim() ?? string.Empty);
        Append(canonical, model.Title?.Trim() ?? string.Empty);
        foreach (var line in lines)
            Append(canonical, line);
        Append(canonical, "|photo");
        Append(canonical, model.PhotoRef?.Trim() ?? string.Empty);
        Append(canonical, model.Initials?.Trim().ToUpperInvariant() ?? string.Empty);

        // Only a point somebody moved enters the key, so every card drawn before D52-G1 keeps the key it has.
        if (model.FocusX != 0.5 || model.FocusY != 0.5)
        {
            Append(canonical, "|focus");
            Append(canonical, model.FocusX.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture));
            Append(canonical, model.FocusY.ToString("0.####", System.Globalization.CultureInfo.InvariantCulture));
        }

        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(canonical.ToString()));
        return Convert.ToHexString(hash).ToLowerInvariant()[..HashLength];
    }

    /// <summary>The path segment of a kind in the card's URL.</summary>
    internal static string Slug(SocialCardKind kind) => kind switch
    {
        SocialCardKind.Space => "space",
        SocialCardKind.Instructor => "instructor",
        SocialCardKind.Event => "event",
        _ => throw new ArgumentOutOfRangeException(nameof(kind), kind, null),
    };

    internal static bool TryParseSlug(string slug, out SocialCardKind kind)
    {
        switch (slug)
        {
            case "space": kind = SocialCardKind.Space; return true;
            case "instructor": kind = SocialCardKind.Instructor; return true;
            case "event": kind = SocialCardKind.Event; return true;
            default: kind = default; return false;
        }
    }

    /// <summary>The root-relative path of a page's card: <c>/og/space/{id}-{hash}.png</c>. The id says whose page it is, the hash says which version of it.</summary>
    internal static string Path(SocialCardKind kind, string id, SocialCardModel model) =>
        $"/og/{Slug(kind)}/{Uri.EscapeDataString(id)}-{For(model)}.png";

    private static void Append(StringBuilder builder, string part) =>
        builder.Append(part.Length).Append(':').Append(part).Append('\n');
}
