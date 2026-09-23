// SPDX-License-Identifier: Apache-2.0
using System.Reflection;
using PdfSharp.Fonts;

namespace FlowOS.Modules.Platform.Infrastructure.Subscriptions;

/// <summary>
/// PDFsharp's own default font resolver reads installed system fonts, which do not exist on a container
/// image and would make rendering depend on the host (#6035). This resolver answers every request with
/// one of two embedded, Cyrillic-capable faces (DejaVu Sans — <c>Subscriptions/Fonts/LICENSE.txt</c>), so
/// the same document renders identically wherever it runs. No italic variant is bundled; PDFsharp
/// simulates italic (a skew transform) when asked for one.
/// </summary>
public sealed class SigningDocumentFontResolver : IFontResolver
{
    public const string RegularFaceName = "DejaVuSans";
    public const string BoldFaceName = "DejaVuSans-Bold";

    private readonly Lazy<byte[]> _regular = new(() => ReadEmbeddedFont("DejaVuSans.ttf"));
    private readonly Lazy<byte[]> _bold = new(() => ReadEmbeddedFont("DejaVuSans-Bold.ttf"));

    public FontResolverInfo ResolveTypeface(string familyName, bool isBold, bool isItalic)
        => new(isBold ? BoldFaceName : RegularFaceName, mustSimulateBold: false, mustSimulateItalic: isItalic);

    public byte[]? GetFont(string faceName) => faceName switch
    {
        RegularFaceName => _regular.Value,
        BoldFaceName => _bold.Value,
        _ => null,
    };

    private static byte[] ReadEmbeddedFont(string fileName)
    {
        var assembly = typeof(SigningDocumentFontResolver).Assembly;
        var resourceName = Array.Find(assembly.GetManifestResourceNames(), n => n.EndsWith(fileName, StringComparison.Ordinal))
            ?? throw new InvalidOperationException($"platform.signing.font_resource_missing:{fileName}");

        using var stream = assembly.GetManifestResourceStream(resourceName)!;
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return buffer.ToArray();
    }
}
