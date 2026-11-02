// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.LearningPaths;
using FlowOS.Web.Leasing;
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.Feed;

public interface IMenuFactsReader
{
    Task<MenuFacts> ReadAsync(PlatformActorId actorId, TenantId? spaceTenant, bool teaches, CancellationToken cancellationToken);
}

// Reads the facts of the tiles from the readers that own them (ADR-0014: each one opens its own scope, so this is safe on a circuit-scoped component).
internal sealed class MenuFactsReader : IMenuFactsReader
{
    private const string DueStatus = "Due";
    private const string ActiveLease = nameof(Modules.Leasing.Domain.HostLeases.HostLeaseStatus.Active);

    private readonly HostFeedSource _host;
    private readonly IPublicScheduleClient _schedule;
    private readonly IEnrollmentClient _enrollments;
    private readonly IRentChargeClient _rent;
    private readonly IHostLeaseClient _leases;
    private readonly ISpaceHallsClient _halls;
    private readonly StudioTime _studioTime;

    public MenuFactsReader(HostFeedSource host, IPublicScheduleClient schedule, IEnrollmentClient enrollments, IRentChargeClient rent, IHostLeaseClient leases, ISpaceHallsClient halls, StudioTime studioTime)
    {
        _host = host;
        _schedule = schedule;
        _enrollments = enrollments;
        _rent = rent;
        _leases = leases;
        _halls = halls;
        _studioTime = studioTime;
    }

    // `spaceTenant` only for one who owns a space, `practitionerActor` only for one with a practitioner profile: a person is asked only for what they hold, so a dark place costs no read.
    public async Task<MenuFacts> ReadAsync(PlatformActorId actorId, TenantId? spaceTenant, bool teaches, CancellationToken cancellationToken)
    {
        var now = _studioTime.UtcNow;

        MenuSpaceToday? spaceToday = null;
        var letsHalls = false;
        var rentalRequests = 0;
        if (spaceTenant is { } tenant)
        {
            var dayStart = _studioTime.StartOfDay(_studioTime.Today);
            var items = await _host.GetAsync(tenant, dayStart, dayStart.AddDays(1)).ConfigureAwait(false);
            spaceToday = MenuFactsRules.SpaceToday(items.Select(i => new MenuClassFact(i.Title, i.StartUtc, i.EndUtc, i.Location, i.CapacityBooked, i.CapacityTotal)), now);

            var leases = await _leases.GetForStudioAsync(tenant, cancellationToken).ConfigureAwait(false);
            rentalRequests = (await _halls.PendingRequestsAsync(tenant, cancellationToken).ConfigureAwait(false)).Count;
            letsHalls = rentalRequests > 0 || leases.Any(l => string.Equals(l.Status, ActiveLease, StringComparison.Ordinal));
        }

        MenuClassFact? teacherNext = null;
        var rentDue = 0;
        var rents = false;
        if (teaches)
        {
            var sessions = await _schedule.GetUpcomingClassesByInstructorAsync(actorId.Value, cancellationToken).ConfigureAwait(false);
            if (sessions.Where(s => s.EndUtc > now).OrderBy(s => s.StartUtc).FirstOrDefault() is { } next)
                teacherNext = new MenuClassFact(next.Title, next.StartUtc, next.EndUtc, next.StudioName, SlotId: next.SlotId);

            var charges = await _rent.GetForPractitionerAsync(actorId, cancellationToken).ConfigureAwait(false);
            rentDue = charges.Count(c => string.Equals(c.Status, DueStatus, StringComparison.Ordinal));
            var granted = await _leases.GetForGranteeAsync(actorId, cancellationToken).ConfigureAwait(false);
            rents = granted.Any(l => string.Equals(l.Status, ActiveLease, StringComparison.Ordinal));
        }

        var enrollments = await _enrollments.GetEnrollmentsForActorAsync(actorId, cancellationToken).ConfigureAwait(false);
        var plans = MenuFactsRules.ActivePlans(enrollments.Select(e => new MenuPlanFact(e.LearningPathTitle, e.OwnerName, e.RequiredComplete, e.RequiredTotal, e.EnrollmentId)));

        return new MenuFacts(spaceToday, teacherNext, plans, rentDue, letsHalls, rents, rentalRequests);
    }
}
