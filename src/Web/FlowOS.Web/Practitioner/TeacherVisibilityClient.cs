// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Platform;
using FlowOS.Web.Scheduling;
using FlowOS.Web.SEO;

namespace FlowOS.Web.Practitioner;

/// <summary>The teacher's own visibility (D52-V2a, #9982): the six-item checklist, and «Нові записи · 4 тижні» on their classes by the channel of the person's first touch.</summary>
/// <param name="NewBookings">Null when it could not be read: the line is then not drawn, never a zero.</param>
public sealed record TeacherVisibility(TeacherVisibilityChecklist Checklist, FirstTouchSources? NewBookings);

public interface ITeacherVisibilityClient
{
    /// <summary>Null when the person has no teacher profile or the checklist could not be read. Its own scope (ADR-0014).</summary>
    Task<TeacherVisibility?> GetAsync(PlatformActorId actorId, CancellationToken cancellationToken);
}

public sealed class TeacherVisibilityClient : ITeacherVisibilityClient
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<TeacherVisibilityClient> _logger;

    public TeacherVisibilityClient(IServiceScopeFactory scopeFactory, ILogger<TeacherVisibilityClient> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public async Task<TeacherVisibility?> GetAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        try
        {
            await using var scope = _scopeFactory.CreateAsyncScope();
            var sp = scope.ServiceProvider;
            var now = sp.GetRequiredService<TimeProvider>().GetUtcNow();

            var profile = await sp.GetRequiredService<GetOwnPractitionerProfileHandler>()
                .HandleAsync(new GetOwnPractitionerProfileQuery(actorId), cancellationToken).ConfigureAwait(false);
            if (profile is null)
                return null;

            // The classes a visitor sees on the page, in any space or online — the same read as the public profile's schedule, over the same 14 days.
            var upcoming = await sp.GetRequiredService<IPublicScheduleClient>().GetUpcomingClassesByInstructorAsync(actorId.Value, cancellationToken).ConfigureAwait(false);
            var inWindow = upcoming.Count(s => s.StartUtc >= now && s.StartUtc <= now + JsonLdSchemas.EventWindow);

            var checklist = TeacherVisibilityChecklist.For(profile, inWindow);
            return new TeacherVisibility(checklist, await ReadNewBookingsAsync(sp, actorId, now, cancellationToken).ConfigureAwait(false));
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "The teacher's visibility checklist could not be read");
            return null;
        }
    }

    // Bookings requested in the last four weeks on classes the teacher owns or leads, wherever they are held. A class that starts after a booking is requested, so the slots are those from the window's start to the booking horizon.
    private async Task<FirstTouchSources?> ReadNewBookingsAsync(IServiceProvider sp, PlatformActorId actorId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        try
        {
            var (firstWeek, from) = FirstTouchSources.WindowAt(now);
            var slots = await sp.GetRequiredService<GetTeacherSlotsInWindowQueryHandler>()
                .HandleAsync(new GetTeacherSlotsInWindowQuery(actorId, from, now.AddDays(90)), cancellationToken).ConfigureAwait(false);
            var weeks = await sp.GetRequiredService<GetFirstTouchBookingCountsQueryHandler>()
                .HandleAsync(new GetFirstTouchBookingCountsQuery(from, now) { Slots = [.. slots.Select(s => new SlotId(s.Id))] }, cancellationToken).ConfigureAwait(false);
            return FirstTouchSources.From(weeks, firstWeek);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            _logger.LogWarning(ex, "The teacher's new bookings by source could not be read");
            return null;
        }
    }
}
