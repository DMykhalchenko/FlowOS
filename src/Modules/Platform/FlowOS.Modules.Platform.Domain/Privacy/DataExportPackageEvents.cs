// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Platform.Domain.Privacy;

// The automated data-export path's four events (#4539). Each carries PrivacyRequestId as well as its own
// package id, because every consumer of these acts on the REQUEST — completing it, alerting on it,
// auditing it — and the request id alone is what the rest of the platform already speaks in.

public sealed record DataExportPackageBuilt(
    PlatformActorId ActorId,
    DataExportPackageId PackageId,
    PrivacyRequestId RequestId,
    string ArtifactReference,
    DateTimeOffset BuiltAtUtc);

// The completion trigger. Per the owner ruling on #4539 this fires when the notification carrying the
// link was accepted by its transport — NOT when the person opened the link. The obligation is to provide
// the data; gating completion on a click would leave every un-opened request open forever, and would
// keep the seven-day admin reminder cadence running against work that is in fact finished.
public sealed record DataExportPackageDelivered(
    PlatformActorId ActorId,
    DataExportPackageId PackageId,
    PrivacyRequestId RequestId,
    string ArtifactReference,
    DateTimeOffset DeliveredAtUtc);

// The access audit trail, and only that. It is what the ruling above traded away as a completion signal,
// so it is worth keeping precisely: it says the dossier was actually fetched, and how many times.
public sealed record DataExportLinkConsumed(
    PlatformActorId ActorId,
    DataExportPackageId PackageId,
    PrivacyRequestId RequestId,
    int UseCount,
    DateTimeOffset ConsumedAtUtc);

// Names the module that did not answer, because the operator finishing this by hand needs to know what
// is missing — not merely that assembly failed.
public sealed record DataExportPackageFailed(
    PlatformActorId ActorId,
    DataExportPackageId PackageId,
    PrivacyRequestId RequestId,
    string Reason,
    DateTimeOffset FailedAtUtc);

// #4666 — the bytes are gone; the row stays as the audit trail that the obligation was met. Raised by
// both DataExportPackage.Collect (the expiry sweep) and .Erase (an Art. 17 erasure collecting early), so a
// consumer that only cares "is the archive gone" does not need to know which path took it.
public sealed record DataExportPackageCollected(
    PlatformActorId ActorId,
    DataExportPackageId PackageId,
    PrivacyRequestId RequestId,
    string CollectedArtifactReference,
    DateTimeOffset CollectedAtUtc);
