// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Platform.Domain.Hiding;

// DEC-139 §1 — one row per person, holding two independent sources of hiding. It sits OVER the person's own
// visibility settings and PractitionerProfile.Status and never modifies them, so clearing a source restores
// exactly the prior visibility: nothing was overwritten, so there is nothing to restore from.
//
// Platform-owned (IPlatformOwned): the subject is a person, and a platform actor has no tenant (DEC-011 (only its InstructorAssignment part is DEC-031's)).
// The key IS the actor, so a second row for one person cannot exist.
public sealed class SubjectHiding : IPlatformOwned, IHasDomainEvents
{
    private readonly List<object> _domainEvents = [];

    public PlatformActorId ActorId { get; private set; }

    // Set while the catalogue hide is in force; the operator and the moment are what §9 says the layer records.
    public DateTimeOffset? CatalogueHiddenAtUtc { get; private set; }
    public PlatformActorId? CatalogueHiddenBy { get; private set; }

    // DEC-317 — the sentence the teacher reads while the hide is in force; null on a hide made before the field existed and after a restore.
    public string? CatalogueDisplayReason { get; private set; }

    public DateTimeOffset? AccountLockedAtUtc { get; private set; }
    public PlatformActorId? AccountLockedBy { get; private set; }

    // Starts at 0 for a row that has never changed; the first change is version 1.
    public long Version { get; private set; }

    public bool IsCatalogueHidden => CatalogueHiddenAtUtc is not null;
    public bool IsAccountLocked => AccountLockedAtUtc is not null;

    // The maximum of the sources (DEC-139 §2). Clearing one leaves the other in force.
    public HidingLevel EffectiveLevel =>
        IsAccountLocked ? HidingLevel.Everywhere
        : IsCatalogueHidden ? HidingLevel.Catalogue
        : HidingLevel.None;

    public IReadOnlyCollection<object> DomainEvents => _domainEvents.AsReadOnly();

    private SubjectHiding() { }

    public static SubjectHiding For(PlatformActorId actorId) => new() { ActorId = actorId };

    public void HideFromCatalogue(PlatformActorId by, DateTimeOffset now, string? displayReason = null)
    {
        if (IsCatalogueHidden)
            throw new InvalidOperationException(HidingErrors.CatalogueAlreadyHidden);

        var trimmed = displayReason?.Trim();
        if (trimmed is not null && (trimmed.Length < HidingRules.MinDisplayReasonLength || trimmed.Length > HidingRules.MaxDisplayReasonLength))
            throw new InvalidOperationException(HidingErrors.DisplayReasonRequired);

        CatalogueHiddenAtUtc = now;
        CatalogueHiddenBy = by;
        CatalogueDisplayReason = trimmed;
        Changed(now);
    }

    public void ClearCatalogueHide(DateTimeOffset now)
    {
        if (!IsCatalogueHidden)
            throw new InvalidOperationException(HidingErrors.CatalogueNotHidden);

        CatalogueHiddenAtUtc = null;
        CatalogueHiddenBy = null;
        CatalogueDisplayReason = null;
        Changed(now);
    }

    public void LockAccount(PlatformActorId by, DateTimeOffset now)
    {
        if (IsAccountLocked)
            throw new InvalidOperationException(HidingErrors.AccountAlreadyLocked);

        AccountLockedAtUtc = now;
        AccountLockedBy = by;
        Changed(now);
    }

    public void ClearAccountLock(DateTimeOffset now)
    {
        if (!IsAccountLocked)
            throw new InvalidOperationException(HidingErrors.AccountNotLocked);

        AccountLockedAtUtc = null;
        AccountLockedBy = null;
        Changed(now);
    }

    public void ClearDomainEvents() => _domainEvents.Clear();

    private void Changed(DateTimeOffset now)
    {
        Version++;
        _domainEvents.Add(new SubjectHidingChanged(ActorId, EffectiveLevel, Version, now));
    }
}
