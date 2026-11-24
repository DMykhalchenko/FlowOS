// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.BuildingBlocks.Domain.Media;

using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Domain.Audit;

namespace FlowOS.Modules.Platform.Application.Tenants;

public sealed class RenameTenantHandler
{
    private readonly ITenantRepository _repository;
    public RenameTenantHandler(ITenantRepository repository) => _repository = repository;

    public async Task HandleAsync(RenameTenantCommand command, CancellationToken cancellationToken)
    {
        var tenant = await _repository.FindAsync(command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("tenant.not_found");
        tenant.Rename(command.Name);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

public sealed class SuspendTenantHandler
{
    private readonly ITenantRepository _repository;
    private readonly OperatorAuditTrail _audit;

    public SuspendTenantHandler(ITenantRepository repository, OperatorAuditTrail audit)
    {
        _repository = repository;
        _audit = audit;
    }

    public async Task<TenantStatusChangeResult> HandleAsync(SuspendTenantCommand command, CancellationToken cancellationToken)
    {
        var tenant = await _repository.FindAsync(command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("tenant.not_found");
        // A repeat is a no-op in the aggregate (no event raised): the trail records what CHANGED, so a
        // double-click or a retry writes nothing rather than a state change that never happened.
        var raised = tenant.DomainEvents.Count;
        var statusBefore = tenant.Status;
        tenant.Suspend(command.Operator.Actor.ToString(), command.Reason, DateTimeOffset.UtcNow, command.DisplayReason);
        var changed = tenant.DomainEvents.Count > raised;
        if (changed)
            _audit.StageChange(command.Operator, OperatorAuditActions.TenantsSuspend, OperatorAuditSubjectKind.Studio, command.TenantId.Value, command.TenantId.Value, command.Reason, TenantAuditChanges.Status(statusBefore, tenant.Status));
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new TenantStatusChangeResult(tenant.Status, changed);
    }
}

public sealed class ActivateTenantHandler
{
    private readonly ITenantRepository _repository;
    private readonly OperatorAuditTrail _audit;

    public ActivateTenantHandler(ITenantRepository repository, OperatorAuditTrail audit)
    {
        _repository = repository;
        _audit = audit;
    }

    public async Task<TenantStatusChangeResult> HandleAsync(ActivateTenantCommand command, CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(command.Reason) || command.Reason.Trim().Length < FlowOS.Modules.Platform.Domain.Tenants.Tenant.MinReasonLength)
            throw new InvalidOperationException("tenant.reason_required");

        var tenant = await _repository.FindAsync(command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("tenant.not_found");
        // A repeat is a no-op in the aggregate (no event raised): the trail records what CHANGED, so a
        // double-click or a retry writes nothing rather than a state change that never happened.
        var raised = tenant.DomainEvents.Count;
        var statusBefore = tenant.Status;
        tenant.Activate(command.Operator.Actor.ToString(), DateTimeOffset.UtcNow);
        var changed = tenant.DomainEvents.Count > raised;
        if (changed)
            _audit.StageChange(command.Operator, OperatorAuditActions.TenantsActivate, OperatorAuditSubjectKind.Studio, command.TenantId.Value, command.TenantId.Value, command.Reason.Trim(), TenantAuditChanges.Status(statusBefore, tenant.Status));
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new TenantStatusChangeResult(tenant.Status, changed);
    }
}

public sealed class DeactivateTenantHandler
{
    private readonly ITenantRepository _repository;
    private readonly OperatorAuditTrail _audit;

    public DeactivateTenantHandler(ITenantRepository repository, OperatorAuditTrail audit)
    {
        _repository = repository;
        _audit = audit;
    }

    public async Task<TenantStatusChangeResult> HandleAsync(DeactivateTenantCommand command, CancellationToken cancellationToken)
    {
        var tenant = await _repository.FindAsync(command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("tenant.not_found");
        // A repeat is a no-op in the aggregate (no event raised): the trail records what CHANGED, so a
        // double-click or a retry writes nothing rather than a state change that never happened.
        var raised = tenant.DomainEvents.Count;
        var statusBefore = tenant.Status;
        tenant.Deactivate(command.Operator.Actor.ToString(), command.Reason, DateTimeOffset.UtcNow);
        var changed = tenant.DomainEvents.Count > raised;
        if (changed)
            _audit.StageChange(command.Operator, OperatorAuditActions.TenantsDeactivate, OperatorAuditSubjectKind.Studio, command.TenantId.Value, command.TenantId.Value, command.Reason, TenantAuditChanges.Status(statusBefore, tenant.Status));
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
        return new TenantStatusChangeResult(tenant.Status, changed);
    }
}

public sealed class SetGoogleSignInEnabledHandler
{
    private readonly ITenantRepository _repository;
    public SetGoogleSignInEnabledHandler(ITenantRepository repository) => _repository = repository;

    public async Task HandleAsync(SetGoogleSignInEnabledCommand command, CancellationToken cancellationToken)
    {
        var tenant = await _repository.FindAsync(command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("tenant.not_found");
        tenant.SetGoogleSignInEnabled(command.Enabled);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

public sealed class SetFacebookSignInEnabledHandler
{
    private readonly ITenantRepository _repository;
    public SetFacebookSignInEnabledHandler(ITenantRepository repository) => _repository = repository;

    public async Task HandleAsync(SetFacebookSignInEnabledCommand command, CancellationToken cancellationToken)
    {
        var tenant = await _repository.FindAsync(command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("tenant.not_found");
        tenant.SetFacebookSignInEnabled(command.Enabled);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

public sealed class SetTenantBookingGateHandler
{
    private readonly ITenantRepository _repository;
    public SetTenantBookingGateHandler(ITenantRepository repository) => _repository = repository;

    public async Task HandleAsync(SetTenantBookingGateCommand command, CancellationToken cancellationToken)
    {
        var tenant = await _repository.FindAsync(command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("tenant.not_found");
        tenant.SetBookingOpensAt(command.BookingOpensAtUtc);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

public sealed class SetTenantCancellationWindowHandler
{
    private readonly ITenantRepository _repository;
    public SetTenantCancellationWindowHandler(ITenantRepository repository) => _repository = repository;

    public async Task HandleAsync(SetTenantCancellationWindowCommand command, CancellationToken cancellationToken)
    {
        var tenant = await _repository.FindAsync(command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("tenant.not_found");
        tenant.SetCancellationWindowHours(command.Hours);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

public sealed class SetBillingContactEmailHandler
{
    private readonly ITenantRepository _repository;
    public SetBillingContactEmailHandler(ITenantRepository repository) => _repository = repository;

    public async Task HandleAsync(SetBillingContactEmailCommand command, CancellationToken cancellationToken)
    {
        var tenant = await _repository.FindAsync(command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("tenant.not_found");
        tenant.SetBillingContactEmail(command.Email);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

public sealed class SetStudioAboutHandler
{
    private readonly ITenantRepository _repository;
    public SetStudioAboutHandler(ITenantRepository repository) => _repository = repository;

    public async Task HandleAsync(SetStudioAboutCommand command, CancellationToken cancellationToken)
    {
        var tenant = await _repository.FindAsync(command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("tenant.not_found");
        tenant.SetAbout(command.About);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

public sealed class UpdateTenantAccentHandler
{
    private readonly ITenantRepository _repository;
    public UpdateTenantAccentHandler(ITenantRepository repository) => _repository = repository;

    public async Task HandleAsync(UpdateTenantAccentCommand command, CancellationToken cancellationToken)
    {
        var tenant = await _repository.FindAsync(command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("tenant.not_found");
        tenant.SetAccent(command.Hex);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

public sealed class SetTenantSocialLinkHandler
{
    private readonly ITenantRepository _repository;
    public SetTenantSocialLinkHandler(ITenantRepository repository) => _repository = repository;

    public async Task HandleAsync(SetTenantSocialLinkCommand command, CancellationToken cancellationToken)
    {
        var tenant = await _repository.FindAsync(command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("tenant.not_found");

        if (string.IsNullOrWhiteSpace(command.Value))
        {
            tenant.ClearSocialLink(command.Network);
        }
        else
        {
            if (!SocialLink.TryCreate(command.Network, command.Value, out var link))
                throw new InvalidOperationException("tenant.social_link_invalid");

            tenant.SetSocialLink(link);
        }

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

public sealed class SetTenantLogoHandler
{
    private readonly ITenantRepository _repository;
    public SetTenantLogoHandler(ITenantRepository repository) => _repository = repository;

    public async Task HandleAsync(SetTenantLogoCommand command, CancellationToken cancellationToken)
    {
        var tenant = await _repository.FindAsync(command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("tenant.not_found");

        if (command.LogoRef is null)
            tenant.ClearLogo();
        else
            tenant.SetLogo(command.LogoRef);

        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

// #5501 — same shape as the Practitioner Add/Remove/ReorderGalleryHandler.
public sealed class AddTenantGalleryItemHandler
{
    private readonly ITenantRepository _repository;
    public AddTenantGalleryItemHandler(ITenantRepository repository) => _repository = repository;

    public async Task HandleAsync(AddTenantGalleryItemCommand command, CancellationToken cancellationToken)
    {
        var tenant = await _repository.FindAsync(command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("tenant.not_found");
        tenant.AddGalleryItem(command.Item);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

public sealed class RemoveTenantGalleryItemHandler
{
    private readonly ITenantRepository _repository;
    public RemoveTenantGalleryItemHandler(ITenantRepository repository) => _repository = repository;

    public async Task HandleAsync(RemoveTenantGalleryItemCommand command, CancellationToken cancellationToken)
    {
        var tenant = await _repository.FindAsync(command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("tenant.not_found");
        tenant.RemoveGalleryItem(MediaRef.From(command.ItemRef));
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

public sealed class ReorderTenantGalleryHandler
{
    private readonly ITenantRepository _repository;
    public ReorderTenantGalleryHandler(ITenantRepository repository) => _repository = repository;

    public async Task HandleAsync(ReorderTenantGalleryCommand command, CancellationToken cancellationToken)
    {
        var tenant = await _repository.FindAsync(command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("tenant.not_found");
        tenant.ReorderGallery([.. command.Order.Select(MediaRef.From)]);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

public sealed class SetTenantCoverFocusHandler
{
    private readonly ITenantRepository _repository;
    public SetTenantCoverFocusHandler(ITenantRepository repository) => _repository = repository;

    public async Task HandleAsync(SetTenantCoverFocusCommand command, CancellationToken cancellationToken)
    {
        var tenant = await _repository.FindAsync(command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("tenant.not_found");
        tenant.SetCoverFocus(CoverFocus.From(command.X, command.Y));
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

public sealed class UpdateStudioSettingsHandler
{
    private readonly ITenantRepository _repository;
    public UpdateStudioSettingsHandler(ITenantRepository repository) => _repository = repository;

    public async Task HandleAsync(UpdateStudioSettingsCommand command, CancellationToken cancellationToken)
    {
        var tenant = await _repository.FindAsync(command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("tenant.not_found");
        tenant.UpdateStudioSettings(
            command.Actor,
            command.StreetAddress,
            command.AddressLocality,
            command.Telephone,
            command.GoogleBusinessProfileUrl,
            command.TimeZoneId,
            command.Coordinates,
            DateTimeOffset.UtcNow);
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

public sealed class ChangeStudioAddressHandler
{
    private readonly ITenantRepository _repository;
    private readonly TimeProvider _time;

    public ChangeStudioAddressHandler(ITenantRepository repository, TimeProvider time)
    {
        _repository = repository;
        _time = time;
    }

    public async Task HandleAsync(ChangeStudioAddressCommand command, CancellationToken cancellationToken)
    {
        var tenant = await _repository.FindAsync(command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("tenant.not_found");
        tenant.ChangeAddress(
            command.Actor,
            command.StreetAddress,
            command.AddressLocality,
            command.AddressNote,
            command.Coordinates,
            _time.GetUtcNow());
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}

public sealed class ChangeStudioDistrictHandler
{
    private readonly ITenantRepository _repository;
    private readonly ICityReference _cities;
    private readonly TimeProvider _time;

    public ChangeStudioDistrictHandler(ITenantRepository repository, ICityReference cities, TimeProvider time)
    {
        _repository = repository;
        _cities = cities;
        _time = time;
    }

    public async Task HandleAsync(ChangeStudioDistrictCommand command, CancellationToken cancellationToken)
    {
        var tenant = await _repository.FindAsync(command.TenantId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("tenant.not_found");

        var slug = string.IsNullOrWhiteSpace(command.DistrictSlug) ? null : command.DistrictSlug.Trim();
        if (slug is not null
            && !(_cities.TryResolveLocality(tenant.AddressLocality, out var city) && city.TryGetDistrict(slug, out _)))
            throw new InvalidOperationException("tenant.district_not_in_city");

        tenant.ChangeDistrict(command.Actor, slug, _time.GetUtcNow());
        await _repository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);
    }
}
