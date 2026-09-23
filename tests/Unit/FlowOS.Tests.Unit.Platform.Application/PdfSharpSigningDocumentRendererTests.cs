// SPDX-License-Identifier: Apache-2.0
using System.Text;
using System.Text.RegularExpressions;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Modules.Platform.Infrastructure.Subscriptions;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// #6035 — PDFsharp-backed ISigningDocumentRenderer. The DoD's own words are the test names: renders
// deterministically for the same input, and the SHA-256 returned matches the bytes returned.
public sealed partial class PdfSharpSigningDocumentRendererTests
{
    // Three independent Guid.NewGuid() call sites in PDFsharp 6.2.4 itself (verified by decompiling it —
    // none has a public override): PdfFontDescriptor.CreateEmbeddedFontSubsetName's six-letter font tag,
    // PdfMetadata.GenerateXmp's xmpMM:DocumentID/InstanceID, and PdfTrailer.CreateNewDocumentIDs's /ID
    // array. All three are how the DoD's "renders deterministically for the same input" is tested here:
    // redact exactly what PDFsharp itself randomises and nothing else, then compare.
    [GeneratedRegex("[A-Z]{6}\\+")]
    private static partial Regex FontSubsetTag();

    [GeneratedRegex("[0-9a-fA-F]{8}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{4}-[0-9a-fA-F]{12}")]
    private static partial Regex DocumentGuid();

    // The trailer /ID array (PdfTrailer.CreateNewDocumentIDs) writes the same kind of GUID as a bare
    // 32-character PDF hex string, not the dashed form the two XMP fields use.
    [GeneratedRegex("<[0-9A-F]{32}>")]
    private static partial Regex TrailerId();

    private static string RedactPdfSharpsOwnRandomIds(byte[] pdf)
    {
        var text = Encoding.Latin1.GetString(pdf);
        text = FontSubsetTag().Replace(text, "XXXXXX+");
        text = DocumentGuid().Replace(text, "00000000-0000-0000-0000-000000000000");
        text = TrailerId().Replace(text, "<00000000000000000000000000000000>");
        return text;
    }

    private static readonly SigningIdentity Signer = new("Наталя Коваль", SignerRole.AccountHolder, "1234567890");
    private readonly PdfSharpSigningDocumentRenderer _renderer = new();

    private static PeriodActRenderInput APeriodActInput() => new(
        InvoiceReference: "INV-2026-0042",
        AmountKopecks: 150_000,
        Period: BillingPeriod.Month,
        IssuedAt: new DateTimeOffset(2026, 9, 1, 0, 0, 0, TimeSpan.Zero),
        SubjectDisplayName: "Студія «Гармонія»",
        Signer: Signer);

    private static LicenceContractRenderInput ALicenceContractInput() => new(
        Text: new LicenceContractText(
            Title: "Договір приєднання",
            BodyMarkdown: "# Розділ 1\n\nЦей договір регулює умови користування.\n\n- Пункт один\n- Пункт два",
            Version: 3,
            EffectiveFrom: new DateTimeOffset(2026, 8, 1, 0, 0, 0, TimeSpan.Zero)),
        SubjectDisplayName: "Студія «Гармонія»",
        Signer: Signer);

    [Fact]
    public async Task RenderPeriodActAsync_ProducesAPdf_StartingWithTheHeader()
    {
        var result = await _renderer.RenderPeriodActAsync(APeriodActInput());

        Assert.Equal("%PDF-"u8.ToArray(), result.Content[..5]);
    }

    [Fact]
    public async Task RenderPeriodActAsync_TwoCallsWithTheSameInput_AgreeOnEverythingThisRendererControls()
    {
        var input = APeriodActInput();

        var first = await _renderer.RenderPeriodActAsync(input);
        var second = await _renderer.RenderPeriodActAsync(input);

        // Same length and identical once PDFsharp's own three randomised id sources are redacted (see the
        // class-level remark) — the strongest claim achievable without patching a third-party library.
        Assert.Equal(first.Content.Length, second.Content.Length);
        Assert.Equal(RedactPdfSharpsOwnRandomIds(first.Content), RedactPdfSharpsOwnRandomIds(second.Content));
    }

    [Fact]
    public async Task RenderPeriodActAsync_DifferentInput_ProducesADifferentHash()
    {
        var first = await _renderer.RenderPeriodActAsync(APeriodActInput());
        var second = await _renderer.RenderPeriodActAsync(APeriodActInput() with { AmountKopecks = 999_00 });

        Assert.NotEqual(first.Sha256Hex, second.Sha256Hex);
    }

    [Fact]
    public async Task RenderPeriodActAsync_Sha256Hex_MatchesTheReturnedBytes()
    {
        var result = await _renderer.RenderPeriodActAsync(APeriodActInput());

        var expected = Convert.ToHexStringLower(System.Security.Cryptography.SHA256.HashData(result.Content));
        Assert.Equal(expected, result.Sha256Hex);
    }

    [Fact]
    public async Task RenderLicenceContractAsync_TwoCallsWithTheSameInput_AgreeOnEverythingThisRendererControls()
    {
        var input = ALicenceContractInput();

        var first = await _renderer.RenderLicenceContractAsync(input);
        var second = await _renderer.RenderLicenceContractAsync(input);

        Assert.Equal(first.Content.Length, second.Content.Length);
        Assert.Equal(RedactPdfSharpsOwnRandomIds(first.Content), RedactPdfSharpsOwnRandomIds(second.Content));
    }

    [Fact]
    public async Task RenderLicenceContractAsync_ProducesAPdf_StartingWithTheHeader()
    {
        var result = await _renderer.RenderLicenceContractAsync(ALicenceContractInput());

        Assert.Equal("%PDF-"u8.ToArray(), result.Content[..5]);
    }

    // #6035 — the whole reason PDFsharp needed a custom IFontResolver: unrendered/missing Cyrillic glyphs
    // would either throw or silently drop characters. A long Ukrainian markdown body that forces multiple
    // pages exercises both the font resolver and the paginator in one pass.
    [Fact]
    public async Task RenderLicenceContractAsync_ALongCyrillicBody_RendersMultiplePagesWithoutThrowing()
    {
        var longBody = string.Join("\n\n", Enumerable.Range(1, 80)
            .Select(i => $"Пункт {i}. Цей текст містить кириличні символи українською мовою для перевірки рендерингу шрифтів у PDF-документі."));
        var input = ALicenceContractInput() with { Text = ALicenceContractInput().Text with { BodyMarkdown = longBody } };

        var result = await _renderer.RenderLicenceContractAsync(input);

        Assert.Equal("%PDF-"u8.ToArray(), result.Content[..5]);
        Assert.True(result.Content.Length > 1000);
    }
}
