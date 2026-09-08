// SPDX-License-Identifier: Apache-2.0
using System.Text;
using FlowOS.Modules.Platform.Infrastructure.Subscriptions;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

// Extractor-only coverage (#5367): no PDF library, no crypto — these pin the byte-level contract
// (ByteRange must exactly bracket the Contents hex digits) independently of FileKeyVerifier's own
// end-to-end PAdES tests, which exercise the same extractor through a real signed artifact.
public sealed class PAdESSignatureExtractorTests
{
    [Fact]
    public void TryExtract_NoByteRangeEntry_FailsAsByteRangeNotFound()
    {
        var pdf = Encoding.Latin1.GetBytes("%PDF-1.7\n1 0 obj\n<< /Type /Catalog >>\nendobj\n%%EOF\n");

        var result = PAdESSignatureExtractor.TryExtract(pdf, out _, out _, out var failureReason);

        Assert.False(result);
        Assert.Equal("platform.signing.filekey_pades_byterange_not_found", failureReason);
    }

    [Fact]
    public void TryExtract_ByteRangeWithNoContentsEntry_FailsAsContentsNotFound()
    {
        var pdf = Encoding.Latin1.GetBytes("%PDF-1.7\n/ByteRange [0 10 20 5]\n%%EOF\n");

        var result = PAdESSignatureExtractor.TryExtract(pdf, out _, out _, out var failureReason);

        Assert.False(result);
        Assert.Equal("platform.signing.filekey_pades_contents_not_found", failureReason);
    }

    [Fact]
    public void TryExtract_TwoByteRangeEntries_FailsAsMultipleSignaturesNotSupported()
    {
        var pdf = Encoding.Latin1.GetBytes(
            "%PDF-1.7\n/ByteRange [0 10 20 5]\n/Contents <AA>\n/ByteRange [0 10 20 5]\n%%EOF\n");

        var result = PAdESSignatureExtractor.TryExtract(pdf, out _, out _, out var failureReason);

        Assert.False(result);
        Assert.Equal("platform.signing.filekey_pades_multiple_signatures_not_supported", failureReason);
    }

    [Fact]
    public void TryExtract_TwoContentsEntries_FailsAsMultipleSignaturesNotSupported()
    {
        var pdf = Encoding.Latin1.GetBytes(
            "%PDF-1.7\n/ByteRange [0 10 20 5]\n/Contents <AA>\n/Contents <BB>\n%%EOF\n");

        var result = PAdESSignatureExtractor.TryExtract(pdf, out _, out _, out var failureReason);

        Assert.False(result);
        Assert.Equal("platform.signing.filekey_pades_multiple_signatures_not_supported", failureReason);
    }

    [Fact]
    public void TryExtract_ByteRangeNumbersDoNotBracketTheContentsHexDigits_FailsAsMismatch()
    {
        // The ByteRange claims to cover [0, 5, 30, 5] but /Contents <AABB> actually sits elsewhere in
        // the file — a mismatch a crafted or corrupted PDF could produce.
        var pdf = Encoding.Latin1.GetBytes("%PDF-1.7\n/ByteRange [0 5 30 5]\n/Contents <AABB>\n%%EOF\n");

        var result = PAdESSignatureExtractor.TryExtract(pdf, out _, out _, out var failureReason);

        Assert.False(result);
        Assert.Equal("platform.signing.filekey_pades_byterange_mismatch", failureReason);
    }

    [Fact]
    public void TryExtract_ByteRangeNotStartingAtZero_FailsAsMismatch()
    {
        var text = "/ByteRange [1 10 30 5]\n/Contents <AABBCCDDEE>\n";
        var pdf = Encoding.Latin1.GetBytes("%PDF-1.7\n" + text);

        var result = PAdESSignatureExtractor.TryExtract(pdf, out _, out _, out var failureReason);

        Assert.False(result);
        Assert.Equal("platform.signing.filekey_pades_byterange_mismatch", failureReason);
    }

    [Fact]
    public void TryExtract_OddLengthHexDigits_FailsAsContentsMalformed()
    {
        var pdf = BuildWellFormedPdf("AAB", out _);

        var result = PAdESSignatureExtractor.TryExtract(pdf, out _, out _, out var failureReason);

        Assert.False(result);
        Assert.Equal("platform.signing.filekey_pades_contents_malformed", failureReason);
    }

    [Fact]
    public void TryExtract_EmptyContents_FailsAsContentsMalformed()
    {
        var pdf = BuildWellFormedPdf("", out _);

        var result = PAdESSignatureExtractor.TryExtract(pdf, out _, out _, out var failureReason);

        Assert.False(result);
        Assert.Equal("platform.signing.filekey_pades_contents_malformed", failureReason);
    }

    // Guards against the "incremental-update"/"shadow attack" class against PDF signatures (Mladenov et
    // al., CCS 2019): the SubmitSignedArtifactCommand handler persists the FULL submitted bytes as the durable signed
    // record, not just the ByteRange-covered slice, so bytes appended after the signed range must be
    // rejected rather than silently accepted as part of "the verified document".
    [Fact]
    public void TryExtract_BytesAppendedAfterTheSignedRange_FailsAsMismatch()
    {
        var pdf = BuildWellFormedPdf("DEADBEEF", out _);
        var withTrailingBytes = pdf.Concat("\n%unsigned incremental update\n"u8.ToArray()).ToArray();

        var result = PAdESSignatureExtractor.TryExtract(withTrailingBytes, out _, out _, out var failureReason);

        Assert.False(result);
        Assert.Equal("platform.signing.filekey_pades_byterange_mismatch", failureReason);
    }

    [Fact]
    public void TryExtract_AWellFormedByteRangeAndContents_ReturnsTheDecodedHexAndTheBracketingContent()
    {
        var pdf = BuildWellFormedPdf("DEADBEEF", out var expectedSignedContent);

        var result = PAdESSignatureExtractor.TryExtract(pdf, out var signedContent, out var cmsDer, out var failureReason);

        Assert.True(result);
        Assert.Null(failureReason);
        Assert.Equal(expectedSignedContent, signedContent);
        Assert.Equal([0xDE, 0xAD, 0xBE, 0xEF], cmsDer);
    }

    // Builds a minimal but byte-accurate "PDF" — real PDF header, a signature-dictionary-shaped body with
    // a real, mutually-consistent /ByteRange and /Contents pair — without needing valid CMS bytes inside
    // Contents, since these tests are about the extraction contract, not signature verification.
    private static byte[] BuildWellFormedPdf(string hex, out byte[] expectedSignedContent)
    {
        const string Prefix = "%PDF-1.7\n/ByteRange [";
        const string Middle = "] /Contents <";
        const string Suffix = "> %%EOF\n";

        var prefixBytes = Encoding.Latin1.GetByteCount(Prefix);
        // ByteRange occupies a fixed-width placeholder so writing the real numbers never shifts any
        // later offset — the same two-phase technique FileKeyVerifierTests uses for its own PAdES fixture.
        var byteRangePlaceholder = string.Join(" ", Enumerable.Repeat("0000000000", 4));
        var withoutContents = Prefix + byteRangePlaceholder + Middle;
        var hexStart = Encoding.Latin1.GetByteCount(withoutContents);
        var hexEnd = hexStart + hex.Length;
        var full = withoutContents + hex + Suffix;
        var bytes = Encoding.Latin1.GetBytes(full);

        var offset1 = 0;
        var length1 = hexStart;
        var offset2 = hexEnd;
        var length2 = bytes.Length - hexEnd;

        var actualByteRange = string.Join(" ", new[] { offset1, length1, offset2, length2 }
            .Select(n => n.ToString().PadLeft(10, '0')));
        var actualByteRangeBytes = Encoding.Latin1.GetBytes(actualByteRange);
        Buffer.BlockCopy(actualByteRangeBytes, 0, bytes, prefixBytes, actualByteRangeBytes.Length);

        expectedSignedContent = new byte[length1 + length2];
        Buffer.BlockCopy(bytes, offset1, expectedSignedContent, 0, length1);
        Buffer.BlockCopy(bytes, offset2, expectedSignedContent, length1, length2);

        return bytes;
    }
}
