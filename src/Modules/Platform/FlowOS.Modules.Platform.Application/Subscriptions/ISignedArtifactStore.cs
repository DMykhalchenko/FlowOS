// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Application.Subscriptions;

// Port for the bytes of a verified signed document (the .p7s/CAdES container), addressed by the opaque
// reference SignatureProof.ArtifactStorageRef carries (#5356). Deliberately NOT IPrivacyExportStore or
// IMediaStore, for the same reason IPrivacyExportStore is not IMediaStore (see its own remarks): a signed
// licence contract or Акт is retained as legal evidence, never expires, is never collected, and has no
// MediaVariant-shaped renditions. What is reused from IPrivacyExportStore's precedent is the SHAPE (an
// opaque string key, Put/Get, no listing), not the port itself.
//
// No DeleteAsync: nothing in this feature's scope ever removes a signed artefact, and adding the method
// now would be capability nobody calls.
public interface ISignedArtifactStore
{
    Task PutAsync(string reference, byte[] content, CancellationToken cancellationToken = default);

    Task<byte[]?> GetAsync(string reference, CancellationToken cancellationToken = default);
}
