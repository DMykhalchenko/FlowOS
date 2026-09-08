// SPDX-License-Identifier: Apache-2.0
using System.Text;
using System.Text.RegularExpressions;

namespace FlowOS.Modules.Platform.Infrastructure.Subscriptions;

// Extracts the embedded CMS/PKCS#7 signature from a PAdES-signed PDF (#5367), for FileKeyVerifier to
// verify with the exact same SignedCms machinery it already uses for CAdES-BES.
//
// NO PDF-PARSING DEPENDENCY WAS ADDED FOR THIS (DoD's documented-reason-none-needed path). Two reasons,
// not one:
//   1. Licensing — the mainstream .NET libraries that model a full PDF object graph are either AGPL
//      (iText7; would force this repo's Apache-2.0 kernel into AGPL wherever it's linked) or commercial
//      (PDFTron/Aspose). Nothing permissively-licensed in the .NET ecosystem does PAdES-aware signature
//      dictionary parsing today.
//   2. It is not needed for what this task actually requires. A PAdES signature's whole design point is
//      that /ByteRange makes it byte-range-addressable WITHOUT interpreting the rest of the PDF object
//      graph (ISO 32000-1 §12.8.1) — a reader locates /ByteRange and /Contents as plain PDF syntax and
//      reads the four integers and the hex string directly. That is what this class does: a targeted
//      regex scan for those two entries, not a general PDF parser. It never touches xref tables,
//      object streams, page trees, or encryption.
//
// SCOPE LIMIT, DELIBERATE: exactly one signature per PDF. A PDF can carry multiple signature fields
// (co-signing, incremental updates) — each would add its own /ByteRange/Contents pair, and this class
// fails closed rather than guessing which one is "the" signature. Extending to multi-signature PDFs is
// real additional work (picking the correct/most-recent one, or verifying all of them) that nothing in
// #5367's acceptance criteria asked for.
//
// FALSE-MATCH RISK, DOCUMENTED RATHER THAN HIDDEN: this scans the WHOLE file as Latin1 text, so a
// PDF whose compressed object streams happen to contain byte sequences that look like "/ByteRange [...]"
// or "/Contents <...>" would be misread. This is exceedingly unlikely in practice — those are the actual
// literal PDF keywords, not something compressed binary produces by chance with any regularity — and a
// false READ from it is not a security hole: TryExtract cross-validates that the ByteRange numbers
// exactly bracket the Contents hex digits (see below), which garbage-matched positions essentially never
// satisfy, so the practical failure mode is a spurious "byterange not found/mismatch" on a small class of
// PDFs, not an incorrectly-accepted signature. A real xref-driven parse would close this gap entirely; it
// is not done here because nothing in this repo's dependency set gets there without reason #1 above.
internal static class PAdESSignatureExtractor
{
    private static readonly Regex ByteRangePattern =
        new(@"/ByteRange\s*\[\s*(\d+)\s+(\d+)\s+(\d+)\s+(\d+)\s*\]", RegexOptions.Compiled);

    private static readonly Regex ContentsPattern =
        new(@"/Contents\s*<([0-9A-Fa-f\s]*)>", RegexOptions.Compiled);

    public static bool TryExtract(byte[] pdf, out byte[] signedContent, out byte[] cmsDer, out string? failureReason)
    {
        signedContent = [];
        cmsDer = [];

        // Latin1: the one encoding where char index == byte index for every one of the 256 possible byte
        // values, which is the only thing that makes a Regex.Match().Index usable as a file offset here.
        // UTF-8 would silently misalign offsets the moment a byte >= 0x80 appears anywhere earlier in the
        // file (binary streams guarantee that), corrupting every ByteRange comparison below.
        var text = Encoding.Latin1.GetString(pdf);

        var byteRangeMatches = ByteRangePattern.Matches(text);
        if (byteRangeMatches.Count == 0)
        {
            failureReason = "platform.signing.filekey_pades_byterange_not_found";
            return false;
        }
        if (byteRangeMatches.Count > 1)
        {
            failureReason = "platform.signing.filekey_pades_multiple_signatures_not_supported";
            return false;
        }

        var contentsMatches = ContentsPattern.Matches(text);
        if (contentsMatches.Count == 0)
        {
            failureReason = "platform.signing.filekey_pades_contents_not_found";
            return false;
        }
        if (contentsMatches.Count > 1)
        {
            failureReason = "platform.signing.filekey_pades_multiple_signatures_not_supported";
            return false;
        }

        if (!TryParseByteRange(byteRangeMatches[0], out var offset1, out var length1, out var offset2, out var length2))
        {
            failureReason = "platform.signing.filekey_pades_byterange_malformed";
            return false;
        }

        var contentsGroup = contentsMatches[0].Groups[1];
        var hexStart = contentsGroup.Index;
        var hexEnd = hexStart + contentsGroup.Length;

        // The ByteRange MUST bracket exactly the /Contents hex digits: range 1 ends precisely where the
        // hex digits begin (the '<' delimiter itself stays inside the signed bytes), range 2 begins
        // precisely where they end (the '>' delimiter stays signed too) — this is the ENTIRE mechanism a
        // PAdES/ISO 32000-1 §12.8.1 signature relies on to sign "the whole file except the signature
        // value". Any other layout means either a malformed/tampered file or a match this targeted parser
        // was not the intended reader for; failing closed here, rather than trusting the ByteRange numbers
        // on their own, is what stops a crafted file from claiming a byte range that doesn't actually
        // correspond to the Contents entry.
        //
        // offset2 + length2 MUST equal the file's own length, not merely stay within it — the caller
        // (the SubmitSignedArtifactCommand handler) persists the FULL submitted byte array as the durable
        // signed record, not just the ByteRange-covered slice, so any byte past the signed range is unsigned
        // content that would ride along as if it had been. This is the "incremental-update" / "shadow
        // attack" class against PDF signatures (Mladenov et al., "1 Trillion Dollar Refund: How To Spoof
        // PDF Signatures", CCS 2019): append a new revision after a validly-signed one — new page content,
        // changed form fields, an extra visible layer — and a verifier that only checks the ORIGINAL
        // byte range reports "verified" over a document nobody actually signed. Rejecting any trailing,
        // unsigned bytes outright is the standard mitigation.
        if (offset1 != 0 || offset1 + length1 != hexStart || offset2 != hexEnd || offset2 + length2 != pdf.Length)
        {
            failureReason = "platform.signing.filekey_pades_byterange_mismatch";
            return false;
        }

        var hexChars = contentsGroup.Value.Where(c => !char.IsWhiteSpace(c)).ToArray();
        if (hexChars.Length == 0 || hexChars.Length % 2 != 0)
        {
            failureReason = "platform.signing.filekey_pades_contents_malformed";
            return false;
        }

        byte[] decodedCmsDer;
        try
        {
            decodedCmsDer = Convert.FromHexString(hexChars);
        }
        catch (FormatException)
        {
            failureReason = "platform.signing.filekey_pades_contents_malformed";
            return false;
        }

        cmsDer = decodedCmsDer;
        // Adobe-style tools reserve a fixed Contents size and zero-pad the unused tail after the real
        // signature — decodedCmsDer keeps that padding rather than trimming it. Harmless: a DER SEQUENCE
        // carries its own length prefix, so SignedCms.Decode reads exactly that many bytes and stops.

        signedContent = new byte[length1 + length2];
        Buffer.BlockCopy(pdf, offset1, signedContent, 0, length1);
        Buffer.BlockCopy(pdf, offset2, signedContent, length1, length2);

        failureReason = null;
        return true;
    }

    private static bool TryParseByteRange(Match match, out int offset1, out int length1, out int offset2, out int length2)
    {
        offset1 = length1 = offset2 = length2 = 0;

        return int.TryParse(match.Groups[1].Value, out offset1)
            && int.TryParse(match.Groups[2].Value, out length1)
            && int.TryParse(match.Groups[3].Value, out offset2)
            && int.TryParse(match.Groups[4].Value, out length2)
            && offset1 >= 0 && length1 >= 0 && offset2 >= 0 && length2 >= 0;
    }
}
