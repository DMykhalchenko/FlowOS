// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Domain.Subscriptions;

/// <summary>
/// Evidence a qualified signature was verified — the signature's own certificate chain and where the
/// signed artefact (the .p7s/CAdES container) is stored, so it can be produced to either party later.
/// </summary>
public readonly record struct SignatureProof(
    SignatureProvider Provider,
    string CertificateSubject,
    string ArtifactStorageRef,
    DateTimeOffset SignedAt,
    DateTimeOffset VerifiedAt);
