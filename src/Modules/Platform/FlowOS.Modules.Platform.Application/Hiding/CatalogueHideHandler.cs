// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Platform.Domain.Hiding;

namespace FlowOS.Modules.Platform.Application.Hiding;

// #6043 / DEC-139 — hide a practitioner from the catalogue and take it back. Authorization (the in-page
// platform gate) is the caller's, as for every /platform client; what is enforced HERE is what only the
// request that acts can re-prove: the reason, and the audit entry staged in the same unit of work as the
// change, so a hide that is not audited does not happen. The person's own settings and profile status are
// never read or written — the whole point of the layer (DEC-139 §1).
public sealed class CatalogueHideHandler
{
    private readonly ISubjectHidingStore _store;
    private readonly OperatorAuditTrail _audit;

    public CatalogueHideHandler(ISubjectHidingStore store, OperatorAuditTrail audit)
    {
        _store = store;
        _audit = audit;
    }

    public async Task HideAsync(HideFromCatalogueCommand command, CancellationToken cancellationToken)
    {
        var reason = RequireReason(command.Reason);
        var displayReason = RequireDisplayReason(command.DisplayReason);
        var actorId = PlatformActorId.From(command.ActorId);

        var hiding = await _store.FindAsync(actorId, cancellationToken).ConfigureAwait(false);
        if (hiding is null)
        {
            hiding = SubjectHiding.For(actorId);
            _store.Add(hiding);
        }

        hiding.HideFromCatalogue(command.Operator.Actor, DateTimeOffset.UtcNow, displayReason);
        _audit.StageChange(command.Operator, OperatorAuditActions.PractitionersCatalogueHide, OperatorAuditSubjectKind.Practitioner, command.ActorId, null, reason,
            [new(OperatorAuditFields.PractitionerCatalogueHidden, OperatorAuditFields.False, OperatorAuditFields.True)]);
        await _store.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task ClearAsync(ClearCatalogueHideCommand command, CancellationToken cancellationToken)
    {
        var reason = RequireReason(command.Reason);

        var hiding = await _store.FindAsync(PlatformActorId.From(command.ActorId), cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException(HidingErrors.CatalogueNotHidden);

        hiding.ClearCatalogueHide(DateTimeOffset.UtcNow);
        _audit.StageChange(command.Operator, OperatorAuditActions.PractitionersCatalogueClear, OperatorAuditSubjectKind.Practitioner, command.ActorId, null, reason,
            [new(OperatorAuditFields.PractitionerCatalogueHidden, OperatorAuditFields.True, OperatorAuditFields.False)]);
        await _store.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }

    private static string RequireDisplayReason(string? displayReason)
    {
        var trimmed = displayReason?.Trim();
        if (trimmed is null || trimmed.Length < HidingRules.MinDisplayReasonLength || trimmed.Length > HidingRules.MaxDisplayReasonLength)
            throw new InvalidOperationException(HidingErrors.DisplayReasonRequired);
        return trimmed;
    }

    private static string RequireReason(string? reason)
    {
        var trimmed = reason?.Trim();
        if (trimmed is null || trimmed.Length < HidingRules.MinReasonLength)
            throw new InvalidOperationException(HidingErrors.ReasonRequired);
        return trimmed;
    }
}
