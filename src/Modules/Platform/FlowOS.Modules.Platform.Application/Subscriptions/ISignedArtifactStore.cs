// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Application.Subscriptions;

// Port for the bytes of a signing-flow document, addressed by the opaque reference the caller mints — the
// verified .p7s/CAdES container SignatureProof.ArtifactStorageRef carries (#5356), or the rendered-but-
// unsigned PDF ISigningDocumentRenderer produced (#6035, which generalised this from the .p7s-only shape
// #5363 shipped). Deliberately NOT IPrivacyExportStore or IMediaStore, for the same reason
// IPrivacyExportStore is not IMediaStore (see its own remarks): a signed licence contract or Акт is
// retained as legal evidence, never expires, is never collected, and has no MediaVariant-shaped
// renditions. What is reused from IPrivacyExportStore's precedent is the SHAPE (an opaque string key,
// Put/Get, no listing), not the port itself.
//
// The reference already carries whatever extension the two artefact kinds need (a verifier mints
// "filekey/<thumbprint>/<guid>.p7s"; a renderer's caller mints its own ".pdf" reference) — this port does
// not append one, so GetAsync needs nothing beyond the same reference PutAsync was given. contentType is
// for the adapter that has a Content-Type header to set (R2); the filesystem adapter ignores it.
//
// No DeleteAsync: nothing in this feature's scope ever removes a signing-flow artefact, and adding the
// method now would be capability nobody calls.
public interface ISignedArtifactStore
{
    Task PutAsync(string reference, byte[] content, string contentType, CancellationToken cancellationToken = default);

    Task<byte[]?> GetAsync(string reference, CancellationToken cancellationToken = default);
}
