// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.AdsConversions;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;

namespace FlowOS.Web.Integrations;

// Anonymous callers: the owner is resolved here from what the address names, never taken from the page. Each operation has its own child scope (ADR-0014).
public sealed class AdPrivacyClient(IServiceScopeFactory scopeFactory, IReleaseFlagGate flags, AdVisit visit) : IAdPrivacyClient
{
    public Task<AdPrivacyOwner?> ArrivedForAsync(CancellationToken cancellationToken) => FindAsync(null, cancellationToken);

    public Task<AdPrivacyOwner?> OwnerOfAsync(AdPage page, CancellationToken cancellationToken) => FindAsync(page, cancellationToken);

    private async Task<AdPrivacyOwner?> FindAsync(AdPage? page, CancellationToken cancellationToken)
    {
        if (visit is not { ClickId: { } clickId, Landing: { } landing } || !flags.IsEnabled(ReleaseFlags.IntegrationsAdsConversions))
            return null;

        await using var scope = scopeFactory.CreateAsyncScope();
        var services = scope.ServiceProvider;
        if (await ResolveAsync(services, landing, cancellationToken).ConfigureAwait(false) is not { } owner)
            return null;

        if (page is not null && page != landing
            && (await ResolveAsync(services, page, cancellationToken).ConfigureAwait(false))?.Recipient != owner.Recipient)
            return null;

        if (!await services.GetRequiredService<IAdsConversionConnectionRepository>().IsOnAsync(owner.Recipient, cancellationToken).ConfigureAwait(false))
            return null;

        return new AdPrivacyOwner(AdsRecipientKey.Of(owner.Recipient), owner.Name, owner.Recipient is AdsRecipient.Teacher, clickId);
    }

    // Not behind the flag: it only deletes.
    public async Task TurnOffAsync(string recipientKey, Guid visitorKey, CancellationToken cancellationToken)
    {
        if (AdsRecipientKey.Parse(recipientKey) is not { } recipient)
            return;

        await using var scope = scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<RefuseAdClickHandler>()
            .HandleAsync(new RefuseAdClickCommand(recipient, visitorKey), cancellationToken).ConfigureAwait(false);
    }

    private static async Task<Owner?> ResolveAsync(IServiceProvider services, AdPage page, CancellationToken cancellationToken)
    {
        var tenants = services.GetRequiredService<ITenantRepository>();
        var profiles = services.GetRequiredService<IPractitionerProfileRepository>();

        switch (page)
        {
            case AdPage.Space space:
                return OfSpace(await tenants.FindBySlugAsync(space.Slug, cancellationToken).ConfigureAwait(false));

            // The public page's own reading: a draft, a deleted or a hidden profile has no page, so no name of it is said here either.
            case AdPage.Teacher teacher:
                var profile = await services.GetRequiredService<GetPublicProfileBySlugHandler>()
                    .HandleAsync(new GetPublicProfileBySlugQuery(teacher.Slug), cancellationToken).ConfigureAwait(false);
                return profile is null ? null : new Owner(new AdsRecipient.Teacher(new PlatformActorId(profile.ActorId)), profile.DisplayName);

            case AdPage.Class booked:
                var slot = await services.GetRequiredService<IScheduleSlotRepository>()
                    .FindByIdAsync(new ScheduleSlotId(booked.SlotId), cancellationToken).ConfigureAwait(false);
                if (slot is null)
                    return null;
                switch (slot.Owner.Kind)
                {
                    case SlotOwnerKind.Studio:
                        return OfSpace(await tenants.FindAsync(new TenantId(slot.Owner.Id), cancellationToken).ConfigureAwait(false));
                    case SlotOwnerKind.Practitioner:
                        var actor = new PlatformActorId(slot.Owner.Id);
                        var teaching = await profiles.FindByActorAsync(actor, cancellationToken).ConfigureAwait(false);
                        return teaching is null ? null : new Owner(new AdsRecipient.Teacher(actor), teaching.DisplayName);
                    default:
                        throw new InvalidOperationException("scheduling.slot_owner_kind_unmapped");
                }

            default:
                return null;
        }
    }

    // A space that is not active shows its status page, not an offer: nothing is counted there.
    private static Owner? OfSpace(Tenant? tenant) =>
        tenant is { Status: TenantStatus.Active } ? new Owner(new AdsRecipient.Space(tenant.Id), tenant.Name) : null;

    private sealed record Owner(AdsRecipient Recipient, string Name);
}
