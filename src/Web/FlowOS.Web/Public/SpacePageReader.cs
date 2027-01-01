// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Platform.Domain.Tenants;
using FlowOS.Web.ClassCatalogue;
using FlowOS.Web.ContentHub;
using FlowOS.Web.LearningPaths;
using FlowOS.Web.Scheduling;
using FlowOS.Web.Student;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Public;

// The page of a space for a request of the app. The site reads the same clients itself: it keeps what it read from the prerender for the circuit (StudioHomeSnapshot).
public sealed class SpacePageReader(
    IStudioPublicHomeClient spaces, IPublicContentClient content, IPlanStartClient plans, IClassCatalogueLinks links, IFollowClient follows, IReleaseFlagGate released, IServiceScopeFactory scopes) : ISpacePageReader
{
    public async Task<SpacePage?> ReadAsync(string slug, PlatformActorId viewer, CancellationToken cancellationToken)
    {
        if (await spaces.GetAsync(slug, cancellationToken) is not { TenantId: { } id } home)
            return await spaces.GetSpaceStatusAsync(slug, cancellationToken) is { } off
                ? new SpacePage(null, off, [], HasLearning: false, SeekOn: false, CanPropose: false, MoreClasses: null, Guide: null, Favorite: null)
                : null;

        var space = new TenantId(id);
        if (!await ExistsForAsync(space, viewer, cancellationToken))
            return null;

        return new SpacePage(
            AsAnybodySees(home), null,
            await content.ListPublishedPagesAsync(slug, cancellationToken),
            (await plans.GetPlansAsync(PlanOwner.Studio(space), cancellationToken)).Count > 0,
            released.IsEnabled(ReleaseFlags.RelationshipsSeek),
            CanPropose: SessionRequestComposer.Recipients(home).Count > 0,
            await links.ForSpaceAsync(slug, cancellationToken), await links.GuideForSpaceAsync(slug, cancellationToken),
            await HostsAsync(space, viewer, cancellationToken) ? null : await follows.IsFollowingStudioAsync(viewer, space, cancellationToken));
    }

    public async Task<bool> SetFavoriteAsync(string slug, PlatformActorId viewer, bool favorite, CancellationToken cancellationToken)
    {
        if (await FindAsync(slug, cancellationToken) is not { } space || !await ExistsForAsync(space, viewer, cancellationToken))
            return false;

        await follows.SetFollowingStudioAsync(viewer, space, favorite, cancellationToken);
        return true;
    }

    // The page names a teacher and links to the public profile; whose account stands behind a name it does not say.
    private static StudioPublicHome AsAnybodySees(StudioPublicHome home) => home with
    {
        Teachers = [.. home.Teachers.Select(t => t with { LinkedActorId = null })],
        // A renting teacher has no row in the space, so the site's home keys them by the account itself: here the row gets a key of its own.
        RentingTeachers = [.. home.RentingTeachersOrEmpty.Select(t => t with { Id = Guid.NewGuid(), LinkedActorId = null })],
        UpcomingSlots = [.. home.UpcomingSlots.Select(s => s with { PractitionerOwnerId = null })],
    };

    private async Task<TenantId?> FindAsync(string slug, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<ITenantRepository>().FindBySlugAsync(slug, cancellationToken) is { Status: TenantStatus.Active } tenant ? tenant.Id : null;
    }

    // The studio of a review account exists for that account alone (DEC-401), as at the public address (PublicSurfaceExistenceMiddleware).
    private async Task<bool> ExistsForAsync(TenantId space, PlatformActorId viewer, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        var withheld = scope.ServiceProvider.GetRequiredService<IWithheldTenants>();
        return !await withheld.IsWithheldAsync(space, cancellationToken) || await withheld.IsReviewAccountOfAsync(space, viewer.Value, cancellationToken);
    }

    private async Task<bool> HostsAsync(TenantId space, PlatformActorId viewer, CancellationToken cancellationToken)
    {
        await using var scope = scopes.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<IStudioHostProbe>().IsHostAsync(viewer, space, cancellationToken);
    }
}
