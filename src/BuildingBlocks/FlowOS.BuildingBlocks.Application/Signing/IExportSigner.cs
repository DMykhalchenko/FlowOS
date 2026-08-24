// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Application.Signing;

// #4361 (DEC-089) — a platform-signed detached signature over an actor-portable export (e.g.
// TrustHistoryExport, #4360). The caller supplies the exact canonical bytes it wants signed/verified;
// this contract does not know or care about the export's shape, so #4360 can stub against it before
// the concrete signing infrastructure lands.
public interface IExportSigner
{
    PlatformSignature Sign(ReadOnlySpan<byte> payload);

    bool Verify(ReadOnlySpan<byte> payload, PlatformSignature signature);
}

// KeyId names which platform key produced/must verify the signature, so a verifier can resolve the
// correct (possibly historical, post-rotation) public key rather than assuming "the current one".
public readonly record struct PlatformSignature(string KeyId, string SignatureBase64);
