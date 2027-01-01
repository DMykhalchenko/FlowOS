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
public sealed class AdConsentClient(IServiceScopeFactory scopeFactory, IReleaseFlagGate flags) : IAdConsentClient
{
    public async Task<AdConsentAsk?> AskForAsync(AdPage page, CancellationToken cancellationToken)
    {
        if (!flags.IsEnabled(ReleaseFlags.IntegrationsAdsConversions))
            return null;

        await using var scope = scopeFactory.CreateAsyncScope();
        var services = scope.ServiceProvider;
        if (await OwnerOfAsync(services, page, cancellationToken).ConfigureAwait(false) is not { } owner)
            return null;

        if (!await services.GetRequiredService<IAdsConversionConnectionRepository>().IsOnAsync(owner.Recipient, cancellationToken).ConfigureAwait(false))
            return null;

        var key = owner.Recipient switch
        {
            AdsRecipient.Space space => $"space:{space.TenantId.Value:N}",
            AdsRecipient.Teacher teacher => $"teacher:{teacher.ActorId.Value:N}",
            _ => throw new ArgumentOutOfRangeException(nameof(page)),
        };
        return new AdConsentAsk(key, owner.Name);
    }

    public async Task AllowAsync(AdPage page, Guid visitorKey, string clickId, string? userAgent, CancellationToken cancellationToken)
    {
        if (!flags.IsEnabled(ReleaseFlags.IntegrationsAdsConversions))
            return;

        await using var scope = scopeFactory.CreateAsyncScope();
        var services = scope.ServiceProvider;
        if (await OwnerOfAsync(services, page, cancellationToken).ConfigureAwait(false) is not { } owner)
            return;

        await services.GetRequiredService<AllowAdClickHandler>()
            .HandleAsync(new AllowAdClickCommand(owner.Recipient, visitorKey, clickId, userAgent), cancellationToken)
            .ConfigureAwait(false);
    }

    // Not behind the flag: a refusal only deletes.
    public async Task RefuseAsync(AdPage page, Guid visitorKey, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var services = scope.ServiceProvider;
        if (await OwnerOfAsync(services, page, cancellationToken).ConfigureAwait(false) is not { } owner)
            return;

        await services.GetRequiredService<RefuseAdClickHandler>()
            .HandleAsync(new RefuseAdClickCommand(owner.Recipient, visitorKey), cancellationToken)
            .ConfigureAwait(false);
    }

    private static async Task<Owner?> OwnerOfAsync(IServiceProvider services, AdPage page, CancellationToken cancellationToken)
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

    // A space that is not active shows its status page, not an offer: nobody is asked there.
    private static Owner? OfSpace(Tenant? tenant) =>
        tenant is { Status: TenantStatus.Active } ? new Owner(new AdsRecipient.Space(tenant.Id), tenant.Name) : null;

    private sealed record Owner(AdsRecipient Recipient, string Name);
}
