// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.ClassCatalogue;
using FlowOS.Web.Presentation;
using FlowOS.Web.Scheduling;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Http;

namespace FlowOS.Web.Public;

// The full schedule of a space for a request of the app (#14047): the reads of StudioClassesPage, answered with what that page shows and nothing else.
public sealed class SpaceClassesReader(
    IPublicScheduleClient schedule, IStudioPublicHomeClient spaces, IClassCatalogueLinks links, IReleaseFlagGate released, PublicSpaceGate gate, IPublicOrigin origin, IHttpContextAccessor http, TimeProvider clock) : ISpaceClassesReader
{
    public async Task<SpaceClasses?> ReadAsync(string slug, DateTimeOffset from, DateTimeOffset to, bool withHead, PlatformActorId viewer, CancellationToken cancellationToken)
    {
        if (await gate.FindAsync(slug, viewer, cancellationToken) is null)
            return null;

        var (name, slots, trial) = await schedule.GetPublicCalendarAsync(slug, from, to, cancellationToken);
        if (name is null)
            return null;

        var now = clock.GetUtcNow();
        return new SpaceClasses(name, [.. slots.Where(s => s.StartUtc > now).Select(AsListed)], trial, withHead ? await HeadAsync(slug, cancellationToken) : null);
    }

    private async Task<SpaceClassesHead> HeadAsync(string slug, CancellationToken cancellationToken)
    {
        var photo = (await spaces.GetAsync(slug, cancellationToken))?.GalleryImagesOrEmpty.FirstOrDefault();
        var nap = await schedule.GetStudioNapProfileAsync(slug, cancellationToken);
        var request = http.HttpContext?.Request;
        var feed = await schedule.GetStudioFeedSubscribeUrlAsync(slug, origin.BaseUri($"{request?.Scheme}://{request?.Host}/"), cancellationToken);
        return new SpaceClassesHead(
            nap?.StreetAddress, nap?.AddressLocality, nap?.Business?.District, nap?.LogoRef, photo, nap?.GoogleBusinessProfileUrl,
            nap?.IsBookingOpen ?? true, nap?.BookingOpensAtUtc, feed,
            released.IsEnabled(ReleaseFlags.RelationshipsSeek), await links.ForSpaceAsync(slug, cancellationToken), await links.GuideForSpaceAsync(slug, cancellationToken));
    }

    // What the rows do not draw stays here. That a teacher is not to be named in markup would tell who hides from the catalogue.
    private static PublicClassSlot AsListed(PublicClassSlot slot) => slot with { Description = null, TeacherAvatarRef = null, InstructorNameableInMarkup = true, BookingOpenedAtUtc = null };
}
