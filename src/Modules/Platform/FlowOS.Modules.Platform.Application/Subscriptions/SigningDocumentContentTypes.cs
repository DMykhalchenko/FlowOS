// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Application.Subscriptions;

// The two artefact kinds ISignedArtifactStore now holds (#6035 generalised it beyond the .p7s-only shape
// #5363 shipped): a rendered-but-unsigned document and the final signed container. A caller passes one of
// these to PutAsync so R2 can set the right Content-Type; centralised because the two literals were
// previously hardcoded independently in FilesystemSignedArtifactStore and R2SignedArtifactStore with
// nothing enforcing they agreed.
public static class SigningDocumentContentTypes
{
    public const string Pdf = "application/pdf";

    public const string Pkcs7Signature = "application/pkcs7-signature";
}
