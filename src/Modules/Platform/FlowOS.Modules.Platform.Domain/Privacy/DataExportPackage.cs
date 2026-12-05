// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Events;

namespace FlowOS.Modules.Platform.Domain.Privacy;

/// <summary>
/// The machine-assembled answer to a <see cref="PrivacyRequestType.DataExport"/> request: what was
/// built, where it was put, and the link it was handed over through (#4539).
/// </summary>
/// <remarks>
/// <para>Platform-scoped for the same reason <see cref="PrivacyRequest"/> is (DEC-011 (only its InstructorAssignment part is DEC-031's)): the subject is a
/// person, and the dossier spans every tenant that person takes part in, so there is no tenant that owns
/// it. Only the READ crosses tenants; the package itself is actor-owned.</para>
///
/// <para>This aggregate deliberately does not touch <see cref="PrivacyRequest"/>. The two are joined by
/// events through the outbox, which is what keeps the manual admin path — an operator pasting a link,
/// shipped in #4533 — working unchanged as the fallback whenever the automated path fails.</para>
/// </remarks>
public sealed class DataExportPackage : IPlatformOwned, IHasDomainEvents
{
    private readonly List<object> _domainEvents = [];

    public DataExportPackageId Id { get; private set; }
    public PlatformActorId ActorId { get; private set; }
    public PrivacyRequestId PrivacyRequestId { get; private set; }
    public DataExportPackageStatus Status { get; private set; }

    // The opaque key the assembled archive was stored under — never a URL (ADR-0011). Null until Built.
    public string? ArtifactRef { get; private set; }
    public DataExportDeliveryLink? DeliveryLink { get; private set; }

    public DateTimeOffset RequestedAtUtc { get; private set; }
    public DateTimeOffset? BuiltAtUtc { get; private set; }
    public DateTimeOffset? DeliveredAtUtc { get; private set; }
    public string? FailureReason { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();

    private DataExportPackage() { }

    /// <summary>Assembly has been started for a request.</summary>
    /// <remarks>
    /// At most one package per <see cref="PrivacyRequestId"/> — a cross-row rule this aggregate cannot see
    /// on its own, so it takes the shape its sibling INV-PRIV-001 already uses: the assembling handler
    /// checks the repository first, and a DB unique index on <c>PrivacyRequestId</c> is the hard backstop
    /// (#4617 owns the mapping). The handler check alone is not enough, because DataExportRequested is
    /// delivered at least once: two concurrent deliveries would each find nothing, each Begin, and leave
    /// the actor with two assembled dossiers and two live links — which is the orphaned-personal-data
    /// outcome <see cref="Build"/>'s second-call refusal exists to prevent, arriving around it.
    /// </remarks>
    public static DataExportPackage Begin(PlatformActorId actorId, PrivacyRequestId privacyRequestId, DateTimeOffset now) =>
        new()
        {
            Id = DataExportPackageId.New(),
            ActorId = actorId,
            PrivacyRequestId = privacyRequestId,
            Status = DataExportPackageStatus.Building,
            RequestedAtUtc = now,
        };

    /// <summary>Assembly finished: the archive is stored, and this is the link it will be handed over through.</summary>
    /// <remarks>
    /// Strict where <see cref="RecordDelivered"/> and <see cref="Fail"/> are forgiving, and the asymmetry
    /// is the interesting part. Those two are driven by at-least-once outbox delivery of something that
    /// already happened, so a repeat is a duplicate message. A second <c>Build</c> is not: it would point
    /// the package at a new archive while a live link still addresses the old one, orphaning stored
    /// personal data that nothing afterwards knows to collect. The assembling handler checks for an
    /// existing package before it starts; if it did not, this refusal is what says so.
    /// </remarks>
    public void Build(string artifactRef, DataExportDeliveryLink deliveryLink, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(artifactRef))
            throw new InvalidOperationException("privacy.export_artifact_ref_required");

        // The link is a readonly record struct with a public primary constructor, so `default` and any
        // hand-built value reach here without ever passing through Issue — and a default link is one with
        // no token, already expired and already exhausted. Accepting it would take the package all the way
        // to Delivered, completing the GDPR obligation, while every download attempt against it fails.
        // The artefact reference above is checked; the credential must be too.
        if (!deliveryLink.IsUsable(now))
            throw new InvalidOperationException("privacy.export_link_unusable");

        if (Status is not DataExportPackageStatus.Building)
            throw new InvalidOperationException("privacy.export_package_not_building");

        Status = DataExportPackageStatus.Built;
        ArtifactRef = artifactRef.Trim();
        DeliveryLink = deliveryLink;
        BuiltAtUtc = now;

        _domainEvents.Add(new DataExportPackageBuilt(ActorId, Id, PrivacyRequestId, ArtifactRef, now));
    }

    /// <summary>The link reached the person — the notification carrying it was accepted by its transport.</summary>
    /// <remarks>
    /// <para>INV-PRIV-002 lives here: a package cannot be delivered before it was built. There is nothing
    /// to deliver, and the event this raises is what completes the <see cref="PrivacyRequest"/> — so a
    /// delivery recorded early would close a GDPR obligation against an artefact that does not exist.
    /// That is #4533's defect, arriving from the other direction.</para>
    ///
    /// <para>A repeat is a no-op rather than a refusal. The caller is an outbox handler and the outbox
    /// delivers at least once; throwing there would turn an ordinary redelivery into a failing background
    /// job, the same reasoning <c>PrivacyRequest.MarkAdministratorsAlerted</c> follows.</para>
    ///
    /// <para>The gate is <b>having been built</b>, not <i>currently</i> being Built, and that distinction
    /// is load-bearing rather than pedantic. A rejected notification calls <see cref="Fail"/> from Built;
    /// when the outbox redelivers and the transport has recovered, the send succeeds and lands here on a
    /// Failed package. Gating on the status would make that ordinary sequence a poison message retrying
    /// forever, while the person already holds a working link and the request never completes. What
    /// actually cannot be delivered is a package with no archive behind it — so that is what is checked.
    /// A late success supersedes the earlier failure; <see cref="FailureReason"/> is kept as the record of
    /// what happened, and the manual path the failure opened is harmless because
    /// <c>PrivacyRequest.Complete</c> refuses a second resolution on its own.</para>
    /// </remarks>
    public void RecordDelivered(DateTimeOffset now)
    {
        if (Status is DataExportPackageStatus.Delivered)
            return;

        if (ArtifactRef is null)
            throw new InvalidOperationException("privacy.export_package_not_built");

        Status = DataExportPackageStatus.Delivered;
        DeliveredAtUtc = now;

        _domainEvents.Add(new DataExportPackageDelivered(ActorId, Id, PrivacyRequestId, ArtifactRef!, now));
    }

    /// <summary>Somebody presented the token and wants the bytes.</summary>
    /// <remarks>
    /// <para>INV-PRIV-003 lives here — expired and exhausted links are refused — and it lives HERE, in the
    /// aggregate, rather than only in the endpoint that serves the download. ADR-0011 section 3 is the
    /// lesson being applied: an access rule enforced only at the edge holds exactly until a second caller
    /// appears.</para>
    ///
    /// <para>A wrong or unknown token, and a package with no link at all, answer with the same
    /// <c>privacy.export_link_invalid</c>: distinguishing them would tell a guesser which halves of their
    /// guess were right. The expired and exhausted keys are deliberately NOT folded into it — they are
    /// reachable only once the token has already matched, so they tell a genuine holder of a stale link
    /// something they know, and a guesser nothing. They exist so the operator handling the fallback can
    /// tell a stale link from a wrong one. The endpoint must still render all three as one flat 404
    /// (#4619) — the distinction is for the log, never for the response.</para>
    /// </remarks>
    public void ConsumeLink(string token, DateTimeOffset now)
    {
        if (Status is not (DataExportPackageStatus.Built or DataExportPackageStatus.Delivered))
            throw new InvalidOperationException("privacy.export_link_invalid");

        if (DeliveryLink is not { } link || !link.Matches(token))
            throw new InvalidOperationException("privacy.export_link_invalid");

        // Read-modify-write on the use count. Two simultaneous downloads can both read the same count,
        // both pass the budget check and both write the same successor — overspending the budget and
        // under-counting the audit trail. The fix belongs to the mapping (#4617): an xmin optimistic
        // concurrency token, exactly as TelegramLinkCode carries for the same reason.
        var consumed = link.Consume(now);
        DeliveryLink = consumed;

        _domainEvents.Add(new DataExportLinkConsumed(ActorId, Id, PrivacyRequestId, consumed.UseCount, now));
    }

    /// <summary>The person who asked takes the file in the app, signed in (#12191).</summary>
    /// <remarks>
    /// <para>The app is a channel every account has, whatever its key; e-mail is the extra one. The package is
    /// normally Delivered already — the in-app card that announces it is the accepted message (#4539: sent, not
    /// opened). A download is never what completes the request; it records a delivery only where none was
    /// recorded, through the same idempotent <see cref="RecordDelivered"/>, so a package whose card could not be
    /// recorded is still closed by its owner taking it.</para>
    ///
    /// <para>No token and no use budget: the caller is authenticated, and the budget exists to bound a
    /// link that may have leaked. The window is still the link's, so an archive the collector is entitled
    /// to remove is never served. A package that failed while its archive still stands can be taken: a
    /// late delivery supersedes the failure, as it does in <see cref="RecordDelivered"/>.</para>
    ///
    /// <para>Anyone but the actor gets the same <c>privacy.export_link_invalid</c> as a wrong token, so the
    /// endpoint answers a stranger's guess and a stale package alike with one flat 404.</para>
    /// </remarks>
    public void TakeInApp(PlatformActorId caller, DateTimeOffset now)
    {
        if (caller != ActorId || ArtifactRef is null || DeliveryLink is not { } link || link.IsExpired(now))
            throw new InvalidOperationException("privacy.export_link_invalid");

        RecordDelivered(now);
    }

    /// <summary>Assembly or delivery did not work, and the request goes back to a human.</summary>
    /// <remarks>
    /// <para>Reachable from <see cref="DataExportPackageStatus.Built"/> as well as from
    /// <see cref="DataExportPackageStatus.Building"/>, because the owner ruling on #4539 makes a
    /// notification the transport rejected a failure: without that edge, a send that never went out would
    /// leave the package sitting in Built while the request looked handled.</para>
    ///
    /// <para>Leaves <see cref="PrivacyRequest"/> untouched by construction — this aggregate cannot reach
    /// it. That is what preserves the manual fallback: the request stays open, in the operator queue,
    /// with a reason naming what went wrong.</para>
    /// </remarks>
    public void Fail(string reason, DateTimeOffset now)
    {
        if (string.IsNullOrWhiteSpace(reason))
            throw new InvalidOperationException("privacy.export_failure_reason_required");

        if (Status is DataExportPackageStatus.Failed)
            return;

        // A delivered package has already discharged the obligation, so this must not change state — but
        // it must not throw either. The mirror image of RecordDelivered above: a first send succeeds, the
        // outbox redelivers, the second send is rejected, and Fail arrives on a Delivered package. Not
        // changing state is what the rule needs, and a no-op achieves it without failing the job.
        if (Status is DataExportPackageStatus.Delivered)
            return;

        Status = DataExportPackageStatus.Failed;
        FailureReason = reason.Trim();

        _domainEvents.Add(new DataExportPackageFailed(ActorId, Id, PrivacyRequestId, FailureReason, now));
    }

    /// <summary>The delivery link has expired: nobody can use it any longer, so the archive is removed.</summary>
    /// <remarks>
    /// <para>Refuses a package whose link has not expired — the owner ruling on #4539 that a collector must
    /// never delete a LIVE package archive, because that turns a working link into a 404 with nothing to
    /// tell the person why. <see cref="Erase"/> is the one caller allowed to bypass this.</para>
    ///
    /// <para>Idempotent when there is nothing left to collect, the same shape as <see cref="RecordDelivered"/>
    /// and <see cref="Fail"/>: a sweep that re-reads a row it already collected before its next
    /// <c>SaveChanges</c> must not fail on what it already did.</para>
    /// </remarks>
    public void Collect(DateTimeOffset now)
    {
        if (ArtifactRef is null)
            return;

        if (DeliveryLink is not { } link || !link.IsExpired(now))
            throw new InvalidOperationException("privacy.export_package_link_not_expired");

        var collected = ArtifactRef;
        ArtifactRef = null;

        _domainEvents.Add(new DataExportPackageCollected(ActorId, Id, PrivacyRequestId, collected, now));
    }

    /// <summary>Art. 17: the actor is being erased, so their export goes with them even while the link is still live.</summary>
    /// <remarks>
    /// The task's own DoD (#4666) is explicit that this must NOT wait for the link to expire — an actor who
    /// asked to be forgotten is not still checking their downloads, so the concern <see cref="Collect"/>'s
    /// expiry guard exists for does not apply here. Idempotent for the same reason as <see cref="Collect"/>.
    /// </remarks>
    public void Erase(DateTimeOffset now)
    {
        if (ArtifactRef is null)
            return;

        var collected = ArtifactRef;
        ArtifactRef = null;

        _domainEvents.Add(new DataExportPackageCollected(ActorId, Id, PrivacyRequestId, collected, now));
    }

    public void ClearDomainEvents() => _domainEvents.Clear();
}
