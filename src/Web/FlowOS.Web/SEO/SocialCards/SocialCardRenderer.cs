// SPDX-License-Identifier: Apache-2.0
using System.Reflection;
using System.Text.RegularExpressions;
using SkiaSharp;

namespace FlowOS.Web.SEO.SocialCards;

/// <summary>
/// Draws a 1200×630 link card (#7545, DEC-299 item 5) in the style of <c>og-default</c>: the beige ground, the wordmark, the address. A pure function of the model and the photo's bytes — the
/// same input draws the same card, which is what lets layer 2 key the stored file by a hash of the model.
/// </summary>
/// <remarks>
/// Every text is at least 40 px at 1200 (<see cref="MinFontSize"/>): a share preview is shown small, and a smaller text is not read. The renderer never shrinks text to fit — it wraps and
/// ends a line with «…» — so no input can draw a line below the floor. The wordmark is the canonical <c>wordmark-mono.svg</c> embedded from the brand folder, not a copy of its path.
/// </remarks>
internal static partial class SocialCardRenderer
{
    internal const int Width = 1200;
    internal const int Height = 630;

    /// <summary>The smallest text on a card, in pixels at 1200 wide.</summary>
    internal const int MinFontSize = 40;

    internal const int TitleSize = 76;
    internal const int BodySize = 40;
    internal const int EyebrowSize = 40;
    internal const int AddressSize = 40;

    /// <summary>The address under the card, as og-default draws it.</summary>
    internal const string Address = "flowos.in.ua";

    private const float Margin = 64;
    private const float WordmarkHeight = 64;
    private const float PhotoSize = 288;
    private const float TitleLine = 84;
    private const float BodyLine = 52;
    private const float ContentTop = 176;
    private const float ContentBottom = 524;
    private const float AddressBaseline = Height - 56;
    private const int MaxBodyLines = 3;

    private static readonly SKColor Paper = SKColor.Parse("#e8ddc8");
    private static readonly SKColor Ink = SKColor.Parse("#2a2620");
    private static readonly SKColor InkSoft = SKColor.Parse("#544b3f");
    private static readonly SKColor TakeInk = SKColor.Parse("#495e30");
    private static readonly SKColor TakeTint = SKColor.Parse("#c9cfa9");

    private static readonly Lazy<SKPath> Wordmark = new(LoadWordmark);

    /// <summary>The card as PNG bytes. <paramref name="photo"/> is the encoded photo (any format Skia decodes) or null.</summary>
    internal static byte[] Render(SocialCardModel model, byte[]? photo = null)
    {
        using var bitmap = new SKBitmap(Width, Height, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(Paper);

        DrawHeader(canvas, model.Eyebrow);

        var hasSide = DrawSide(canvas, model, photo);
        var textWidth = hasSide ? Width - Margin - PhotoSize - 40 - Margin : Width - 2 * Margin;

        using var titleFont = new SKFont(SocialCardFonts.Display(600), TitleSize) { Edging = SKFontEdging.SubpixelAntialias };
        using var bodyFont = new SKFont(SocialCardFonts.Sans(400), BodySize) { Edging = SKFontEdging.SubpixelAntialias };

        var body = model.Lines.Where(l => !string.IsNullOrWhiteSpace(l)).Take(MaxBodyLines)
            .Select(l => Ellipsize(l.Trim(), bodyFont, textWidth)).ToList();
        var bodyHeight = body.Count * BodyLine;
        var gap = body.Count > 0 ? 20f : 0f;
        var titleRoom = ContentBottom - ContentTop - bodyHeight - gap;
        var titleLines = Wrap(model.Title.Trim(), titleFont, textWidth, Math.Max(1, (int)(titleRoom / TitleLine)));

        using var titlePaint = new SKPaint { Color = Ink, IsAntialias = true };
        var y = ContentTop + TitleSize * 0.86f;
        foreach (var line in titleLines)
        {
            canvas.DrawText(line, Margin, y, SKTextAlign.Left, titleFont, titlePaint);
            y += TitleLine;
        }

        using var bodyPaint = new SKPaint { Color = InkSoft, IsAntialias = true };
        y = ContentTop + titleLines.Count * TitleLine + gap + BodySize * 0.9f;
        foreach (var line in body)
        {
            canvas.DrawText(line, Margin, y, SKTextAlign.Left, bodyFont, bodyPaint);
            y += BodyLine;
        }

        DrawAddress(canvas);

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    /// <summary>
    /// The platform's own share card (<c>wwwroot/brand/og-default.png</c>, used by every page that has no card of its own): the wordmark centred, the slogan, a rule and the address — drawn
    /// by the same renderer, so the address is at the 40 px floor like every other text of a card (#7545, DEC-299 item 5). The file in the repository is this output.
    /// </summary>
    internal static byte[] RenderDefault()
    {
        using var bitmap = new SKBitmap(Width, Height, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(Paper);

        // The wordmark, centred, 128 px tall.
        var path = Wordmark.Value;
        var bounds = path.Bounds;
        const float markHeight = 128;
        var scale = markHeight / bounds.Height;
        using var markPaint = new SKPaint { Color = Ink, IsAntialias = true, Style = SKPaintStyle.Fill };
        canvas.Save();
        canvas.Translate(Width / 2f - bounds.MidX * scale, 112 - bounds.Top * scale);
        canvas.Scale(scale);
        canvas.DrawPath(path, markPaint);
        canvas.Restore();

        // The slogan in the display face, one line, centred.
        using var sloganFont = new SKFont(SocialCardFonts.Display(500), 64) { Edging = SKFontEdging.SubpixelAntialias };
        using var sloganPaint = new SKPaint { Color = Ink, IsAntialias = true };
        canvas.DrawText(SocialCardText.Slogan, Width / 2f, 408, SKTextAlign.Center, sloganFont, sloganPaint);

        // A short rule, then the address at 40 px.
        using var rule = new SKPaint { Color = InkSoft.WithAlpha(110), IsAntialias = true, StrokeWidth = 2 };
        canvas.DrawLine(Width / 2f - 70, 472, Width / 2f + 70, 472, rule);

        using var addressFont = new SKFont(SocialCardFonts.Sans(500), AddressSize) { Edging = SKFontEdging.SubpixelAntialias };
        using var addressPaint = new SKPaint { Color = InkSoft, IsAntialias = true };
        canvas.DrawText(Address, Width / 2f, 548, SKTextAlign.Center, addressFont, addressPaint);

        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    private static void DrawHeader(SKCanvas canvas, string eyebrow)
    {
        var path = Wordmark.Value;
        var bounds = path.Bounds;
        var scale = WordmarkHeight / bounds.Height;
        using var paint = new SKPaint { Color = Ink, IsAntialias = true, Style = SKPaintStyle.Fill };
        canvas.Save();
        canvas.Translate(Margin - bounds.Left * scale, Margin - bounds.Top * scale);
        canvas.Scale(scale);
        canvas.DrawPath(path, paint);
        canvas.Restore();

        if (string.IsNullOrWhiteSpace(eyebrow))
            return;

        using var font = new SKFont(SocialCardFonts.Sans(600), EyebrowSize) { Edging = SKFontEdging.SubpixelAntialias };
        using var eyebrowPaint = new SKPaint { Color = TakeInk, IsAntialias = true };
        var text = Ellipsize(eyebrow.Trim(), font, 520);
        canvas.DrawText(text, Width - Margin, Margin + WordmarkHeight * 0.72f, SKTextAlign.Right, font, eyebrowPaint);
    }

    // A photo on the right, or — for an instructor without one — a circle with the initials. Returns whether the right side is taken.
    private static bool DrawSide(SKCanvas canvas, SocialCardModel model, byte[]? photo)
    {
        var left = Width - Margin - PhotoSize;
        var rect = new SKRect(left, ContentTop, left + PhotoSize, ContentTop + PhotoSize);

        if (photo is { Length: > 0 })
        {
            // Untrusted bytes: a photo the decoder rejects is no photo (the card still draws), never an exception.
            using var codec = SKCodec.Create(new SKMemoryStream(photo));
            using var decoded = codec is null ? null : SKBitmap.Decode(codec);
            if (decoded is not null)
            {
                var side = Math.Min(decoded.Width, decoded.Height);
                // D52-G1, DEC-424: the square is cut around the point the owner touched, kept inside the picture; at the centre this is the plain centred cut.
                var left0 = Math.Clamp((float)(model.FocusX * decoded.Width - side / 2d), 0f, decoded.Width - side);
                var top0 = Math.Clamp((float)(model.FocusY * decoded.Height - side / 2d), 0f, decoded.Height - side);
                var source = new SKRect(left0, top0, left0 + side, top0 + side);
                canvas.Save();
                canvas.ClipRoundRect(new SKRoundRect(rect, 28), antialias: true);
                using var paint = new SKPaint { IsAntialias = true };
                using var image = SKImage.FromBitmap(decoded);
                canvas.DrawImage(image, source, rect, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.Linear), paint);
                canvas.Restore();
                return true;
            }
        }

        if (model.Kind != SocialCardKind.Instructor || string.IsNullOrWhiteSpace(model.Initials))
            return false;

        using var circle = new SKPaint { Color = TakeTint, IsAntialias = true };
        canvas.DrawCircle(rect.MidX, rect.MidY, PhotoSize / 2, circle);
        using var font = new SKFont(SocialCardFonts.Display(600), 120) { Edging = SKFontEdging.SubpixelAntialias };
        using var ink = new SKPaint { Color = TakeInk, IsAntialias = true };
        canvas.DrawText(model.Initials.Trim().ToUpperInvariant(), rect.MidX, rect.MidY + 40, SKTextAlign.Center, font, ink);
        return true;
    }

    private static void DrawAddress(SKCanvas canvas)
    {
        using var font = new SKFont(SocialCardFonts.Sans(500), AddressSize) { Edging = SKFontEdging.SubpixelAntialias };
        using var paint = new SKPaint { Color = InkSoft, IsAntialias = true };
        canvas.DrawText(Address, Margin, AddressBaseline, SKTextAlign.Left, font, paint);
    }

    // Greedy word wrap to at most maxLines lines; what does not fit ends the last line with «…». A word longer than a line is broken by character.
    internal static List<string> Wrap(string text, SKFont font, float width, int maxLines)
    {
        var lines = new List<string>();
        var words = WhitespaceRun().Split(text).Where(w => w.Length > 0).ToList();
        var current = string.Empty;

        for (var i = 0; i < words.Count; i++)
        {
            var candidate = current.Length == 0 ? words[i] : current + " " + words[i];
            if (font.MeasureText(candidate) <= width)
            {
                current = candidate;
                continue;
            }

            if (current.Length > 0)
            {
                lines.Add(current);
                current = string.Empty;
                i--;
                if (lines.Count == maxLines)
                    return EndWithEllipsis(lines, font, width, remaining: true);
                continue;
            }

            // one word wider than the line: take as many characters as fit
            var word = words[i];
            var take = word.Length;
            while (take > 1 && font.MeasureText(word[..take]) > width)
                take--;
            lines.Add(word[..take]);
            words[i] = word[take..];
            i--;
            if (words[i + 1].Length == 0)
                words.RemoveAt(i + 1);
            if (lines.Count == maxLines)
                return EndWithEllipsis(lines, font, width, remaining: true);
        }

        if (current.Length > 0)
            lines.Add(current);

        return lines.Count > maxLines ? EndWithEllipsis(lines.Take(maxLines).ToList(), font, width, remaining: true) : lines;
    }

    private static List<string> EndWithEllipsis(List<string> lines, SKFont font, float width, bool remaining)
    {
        if (remaining && lines.Count > 0)
            lines[^1] = Ellipsize(lines[^1] + "…", font, width, force: true);
        return lines;
    }

    internal static string Ellipsize(string text, SKFont font, float width, bool force = false)
    {
        if (!force && font.MeasureText(text) <= width)
            return text;

        var core = text.TrimEnd('…');
        while (core.Length > 1 && font.MeasureText(core + "…") > width)
            core = core[..^1];
        return core.TrimEnd() + "…";
    }

    [GeneratedRegex(@"\s+")]
    private static partial Regex WhitespaceRun();

    // The canonical wordmark: the paths of the brand SVG (embedded, not copied here), drawn as one path.
    private static SKPath LoadWordmark()
    {
        using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("social-card/wordmark-mono.svg")
                           ?? throw new InvalidOperationException("the wordmark resource is not in the assembly");
        using var reader = new StreamReader(stream);
        var svg = reader.ReadToEnd();

        using var all = new SKPathBuilder { FillType = SKPathFillType.EvenOdd };
        foreach (Match m in Regex.Matches(svg, @"<path[^>]*\sd=""([^""]+)"""))
        {
            using var part = SKPath.ParseSvgPathData(m.Groups[1].Value);
            if (part is not null)
                all.AddPath(part);
        }

        return all.Detach();
    }
}
