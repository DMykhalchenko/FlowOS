// SPDX-License-Identifier: Apache-2.0
using PdfSharp.Drawing;
using PdfSharp.Pdf;

namespace FlowOS.Modules.Platform.Infrastructure.Subscriptions;

/// <summary>
/// Paginated top-to-bottom text layout for <see cref="PdfSharpSigningDocumentRenderer"/> (#6035): word-
/// wraps within the content width, starts a new page when a block would overflow, and never mutates
/// <see cref="Document"/>'s <c>Info</c> — the caller sets <c>CreationDate</c>/producer fields so two runs
/// over the same input agree on everything they control.
/// </summary>
/// <remarks>
/// <b>Not quite byte-identical, and that ceiling is PDFsharp's, not this renderer's.</b> Decompiling
/// PDFsharp 6.2.4 turned up three independent, unconditional <c>Guid.NewGuid()</c> call sites in its own
/// save pipeline, none with a public override:
/// <see cref="PdfSharp.Pdf.Advanced.PdfFontDescriptor.CreateEmbeddedFontSubsetName"/>'s six-letter font-
/// disambiguation tag (PDF Reference §5.5.3, regardless of <see cref="PdfFontEmbedding"/>),
/// <c>PdfSharp.Pdf.PdfMetadata.GenerateXmp</c>'s <c>xmpMM:DocumentID</c>/<c>InstanceID</c>, and
/// <c>PdfSharp.Pdf.Advanced.PdfTrailer.CreateNewDocumentIDs</c>'s trailer <c>/ID</c> array. Nothing in
/// this class or its callers reads the wall clock or calls <c>System.Random</c>, so those three ids are
/// the ONLY source of variation — two renders of the same input differ at exactly those bytes and are
/// otherwise identical (verified in <c>PdfSharpSigningDocumentRendererTests</c> by redacting precisely
/// those three shapes and asserting equality). The real usage pattern (DEC-125's successor: render ONCE,
/// pin the SHA-256, never re-render to compare) never depends on the stronger, unachievable guarantee.
/// </remarks>
internal sealed class PdfTextFlow
{
    private const double MarginPt = 56.7; // ~20mm at 72pt/inch
    private const double BodySize = 11;

    // EmbedCompleteFontFile, not the default subsetted embedding: a signing document is a handful of
    // pages, not a font-heavy design file, so the larger file the complete font costs is the right side
    // of that trade — and unlike a subset, it never needs to be regenerated if a later page in the same
    // render needs a glyph an earlier subset pass didn't include.
    private static readonly XPdfFontOptions FontOptions = new(PdfFontEncoding.Unicode, PdfFontEmbedding.EmbedCompleteFontFile);

    private readonly string _fontFamily;
    private readonly XFont _regular;
    private double _y;
    private PdfPage _page;
    private XGraphics _gfx;

    public PdfTextFlow(PdfDocument document, string fontFamily)
    {
        Document = document;
        _fontFamily = fontFamily;
        _regular = new XFont(fontFamily, BodySize, XFontStyleEx.Regular, FontOptions);
        _page = AddPage();
        _gfx = XGraphics.FromPdfPage(_page);
        _y = MarginPt;
    }

    public PdfDocument Document { get; }

    private double ContentWidth => _page.Width.Point - 2 * MarginPt;

    public void DrawTitle(string text) => DrawWrapped(text, new XFont(_fontFamily, 16, XFontStyleEx.Bold, FontOptions), spacingAfter: 18);

    public void DrawHeading(string text, int level)
    {
        var size = level <= 1 ? 14 : 12;
        DrawWrapped(text, new XFont(_fontFamily, size, XFontStyleEx.Bold, FontOptions), spacingAfter: 10);
    }

    public void DrawParagraph(string text) => DrawWrapped(text, _regular, spacingAfter: 8);

    public void DrawListItem(string text, string prefix) => DrawWrapped(prefix + " " + text, _regular, spacingAfter: 4);

    public void DrawSpacer(double points) => _y += points;

    public byte[] Save()
    {
        using var stream = new MemoryStream();
        Document.Save(stream, closeStream: false);
        return stream.ToArray();
    }

    private void DrawWrapped(string text, XFont font, double spacingAfter)
    {
        var lineHeight = font.GetHeight();
        foreach (var line in WrapLines(text, font))
        {
            EnsureSpace(lineHeight);
            _gfx.DrawString(line, font, XBrushes.Black, new XRect(MarginPt, _y, ContentWidth, lineHeight), XStringFormats.TopLeft);
            _y += lineHeight;
        }

        _y += spacingAfter;
    }

    private IEnumerable<string> WrapLines(string text, XFont font)
    {
        var words = text.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        if (words.Length == 0)
        {
            yield return string.Empty;
            yield break;
        }

        var line = words[0];
        for (var i = 1; i < words.Length; i++)
        {
            var candidate = line + " " + words[i];
            if (_gfx.MeasureString(candidate, font).Width <= ContentWidth)
            {
                line = candidate;
                continue;
            }

            yield return line;
            line = words[i];
        }

        yield return line;
    }

    private void EnsureSpace(double neededHeight)
    {
        if (_y + neededHeight <= _page.Height.Point - MarginPt)
            return;

        _page = AddPage();
        _gfx = XGraphics.FromPdfPage(_page);
        _y = MarginPt;
    }

    private PdfPage AddPage()
    {
        var page = Document.AddPage();
        page.Size = PdfSharp.PageSize.A4;
        return page;
    }
}
