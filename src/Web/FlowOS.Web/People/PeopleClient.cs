// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Attendance.Application.Queries;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.Compliance.Application.Commands;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Security;
using Microsoft.AspNetCore.Identity;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.LearningPaths.Application.Commands;
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Payments.Domain.Aggregates;
using FlowOS.Modules.Payments.Domain.ValueObjects;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Web.Booking;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Scheduling;
using FlowOS.Web.Profile;
using FlowOS.Web.Student;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.People;

// SCOPE ISOLATION (ADR-0014, #2453) — every operation resolves its handlers from a fresh DI child scope, like
// FollowClient/ClientRelationshipsClient, so the list racing a settings-ring neighbour never shares (and races
// on) the one circuit-scoped DbContext.
public sealed class PeopleClient : IPeopleClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    private readonly ISpaceStaffGuard _staff;

    public PeopleClient(IServiceScopeFactory scopeFactory, ISpaceStaffGuard staff)
    {
        _scopeFactory = scopeFactory;
        _staff = staff;
    }

    public Task<PeoplePageDto> GetTeacherPeopleAsync(PlatformActorId teacherId, PeopleQuery query, CancellationToken cancellationToken)
        => GetPageAsync(teacherId, query, LoadComposedAsync, cancellationToken);

    // A class that ended is looked back at this long for a mark still owed; the future is read as far as the teacher's own «Мої заняття» does.
    private static readonly TimeSpan BookedLookBack = TimeSpan.FromDays(14);
    private static readonly TimeSpan BookedHorizon = TimeSpan.FromDays(60);

    public async Task<IReadOnlyList<BookedPersonDto>> GetTeacherBookedAsync(PlatformActorId teacherId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var window = await sp.GetRequiredService<IScheduleSlotRepository>()
            .GetOwnedOrLedInWindowAsync(teacherId, [], now - BookedLookBack, now + BookedHorizon, cancellationToken).ConfigureAwait(false);
        var slots = window
            .Where(s => s.Owner.Kind == SlotOwnerKind.Practitioner && s.Owner.Id == teacherId.Value
                && s.Status != ScheduleSlotStatus.Draft && s.Status != ScheduleSlotStatus.Cancelled)
            .ToDictionary(s => s.Id.Value);
        if (slots.Count == 0)
            return [];

        var bookings = await sp.GetRequiredService<IBookingRepository>().GetBySlotIdsAsync([.. slots.Keys.Select(id => new FlowOS.Modules.Booking.Domain.ValueObjects.SlotId(id))], cancellationToken).ConfigureAwait(false);
        var seats = bookings
            .Where(b => b.Status == BookingStatus.Confirmed && b.Subject.Kind == FlowOS.Modules.Booking.Domain.ValueObjects.BookingSubjectKind.PlatformActor && b.Subject.Id != teacherId.Value)
            .ToList();
        if (seats.Count == 0)
            return [];

        // A class that has not ended owes nothing yet; one that has is still owed only until the teacher has closed it (sealed, abandoned or moved).
        var occurrences = sp.GetRequiredService<IActOccurrenceRepository>();
        var closed = new HashSet<Guid>();
        foreach (var slotId in seats.Select(b => b.SlotId.Value).Distinct().Where(id => slots[id].ScheduledRange.EndUtc <= now))
        {
            var occurrence = await occurrences.FindBySlotAsync(new FlowOS.Modules.Attendance.Domain.ValueObjects.SlotId(slotId), BookingRouteSelector.For(slots[slotId]).TenantOfPlace, cancellationToken).ConfigureAwait(false);
            if (occurrence is not null && occurrence.Status is not (FlowOS.Modules.Attendance.Domain.ValueObjects.OccurrenceStatus.Open or FlowOS.Modules.Attendance.Domain.ValueObjects.OccurrenceStatus.Closing))
                closed.Add(slotId);
        }

        // One row per person, at the soonest class still owed.
        var soonest = seats
            .Where(b => !closed.Contains(b.SlotId.Value))
            .GroupBy(b => b.Subject.Id)
            .Select(g => g.OrderBy(b => slots[b.SlotId.Value].ScheduledRange.StartUtc).First())
            .OrderBy(b => slots[b.SlotId.Value].ScheduledRange.StartUtc)
            .ToList();
        if (soonest.Count == 0)
            return [];

        var named = await ResolveNamesAsync(
            sp, [.. soonest.Select(b => new PersonRowDto(b.Subject.AsPlatformActorId(), string.Empty, null, PersonRelation.None, false, false, false, null, null, 0, []))], cancellationToken).ConfigureAwait(false);
        var byActor = named.ToDictionary(r => r.ActorId.Value);

        return [.. soonest.Select(b =>
        {
            var slot = slots[b.SlotId.Value];
            var face = byActor[b.Subject.Id];
            return new BookedPersonDto(face.ActorId, face.DisplayName, face.AvatarUrl, slot.Id.Value, slot.Title, slot.ScheduledRange.StartUtc);
        })];
    }

    // Missed and cancelled classes are looked for this far back.
    private static readonly TimeSpan VisitsLookBack = TimeSpan.FromDays(3 * 365);

    // #13594 — the rhythm of a studio's classes is read over four weeks behind and four ahead.
    private static readonly TimeSpan StudioWindow = TimeSpan.FromDays(28);
    private const double StudioWindowWeeks = 8;

    public async Task<IReadOnlyList<TeacherStudio>> GetTeacherStudiosAsync(PlatformActorId teacherId, IReadOnlyCollection<TenantId> ownSpaces, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var classes = await sp.GetRequiredService<GetLeaderClassesQueryHandler>()
            .HandleAsync(new GetLeaderClassesQuery(teacherId, [.. ownSpaces.Select(s => s.Value)], now - StudioWindow, now + StudioWindow), cancellationToken).ConfigureAwait(false);

        var tenants = sp.GetRequiredService<ITenantRepository>();
        var studios = new List<TeacherStudio>();
        foreach (var byTenant in classes.Where(c => c.Place is LeaderClassPlace.Studio && c.TenantId is not null).GroupBy(c => c.TenantId!.Value))
        {
            if (await tenants.FindAsync(new TenantId(byTenant.Key), cancellationToken).ConfigureAwait(false) is { } tenant)
                studios.Add(new TeacherStudio(byTenant.Key, tenant.Name, tenant.Slug, Math.Max(1, (int)Math.Round(byTenant.Count() / StudioWindowWeeks, MidpointRounding.AwayFromZero))));
        }

        return [.. studios.OrderByDescending(s => s.PerWeek).ThenBy(s => s.Name, StringComparer.CurrentCulture)];
    }

    // What the student's own cancel writes: «student_cancelled» from the class sheet and the cancel link, «client_request» from Telegram. Anything else is the space's, the teacher's or the system's doing.
    internal static readonly string[] OwnCancellationCodes = ["student_cancelled", "client_request"];

    public async Task<IReadOnlyList<StudentVisit>> GetTeacherStudentVisitsAsync(PlatformActorId teacherId, PlatformActorId studentId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        // «прийшла» is the same rows the card counts: the pair's acts (DEC-097).
        var occurrences = sp.GetRequiredService<IActOccurrenceRepository>();
        var acts = await sp.GetRequiredService<ITeacherClientRepository>().ListActOccurrencesAsync(teacherId, studentId, cancellationToken).ConfigureAwait(false);
        var outcomes = (await occurrences.FindSlotsOfAsync(acts, cancellationToken).ConfigureAwait(false))
            .Values
            .Distinct()
            .ToDictionary(id => id, _ => StudentVisitOutcome.Came);

        // Missed and cancelled are looked for only in the teacher's own classes — owned, or led inside a studio (#6294) — so nothing of another teacher's book is shown.
        var roster = await sp.GetRequiredService<IStudioInstructorRepository>().GetByLinkedActorIdsAsync([teacherId], cancellationToken).ConfigureAwait(false);
        var scheduling = sp.GetRequiredService<IScheduleSlotRepository>();
        var slots = (await scheduling.GetOwnedOrLedInWindowAsync(teacherId, [.. roster.Select(i => i.Id)], now - VisitsLookBack, now, cancellationToken).ConfigureAwait(false))
            .Where(s => s.Status != ScheduleSlotStatus.Draft)
            .ToDictionary(s => s.Id.Value);

        // An attended class outside that window (older, or led as a substitute) is still a visit and is read on its own.
        foreach (var id in outcomes.Keys.Where(id => !slots.ContainsKey(id)).ToList())
        {
            if (await scheduling.FindByIdAsync(new ScheduleSlotId(id), cancellationToken).ConfigureAwait(false) is { } slot)
                slots[id] = slot;
            else
                outcomes.Remove(id);
        }

        if (slots.Count == 0)
            return [];

        var subject = FlowOS.Modules.Attendance.Domain.ValueObjects.TrustSubjectRef.From(studentId);
        var clientIds = (await sp.GetRequiredService<IClientRepository>().GetByLinkedActorAcrossTenantsAsync(studentId, cancellationToken).ConfigureAwait(false))
            .Select(c => c.Id.Value)
            .ToHashSet();
        var mine = (await sp.GetRequiredService<IBookingRepository>()
                .GetBySlotIdsAsync([.. slots.Keys.Select(id => new FlowOS.Modules.Booking.Domain.ValueObjects.SlotId(id))], cancellationToken).ConfigureAwait(false))
            .Where(b => b.Subject.Kind == FlowOS.Modules.Booking.Domain.ValueObjects.BookingSubjectKind.PlatformActor ? b.Subject.Id == studentId.Value : clientIds.Contains(b.Subject.Id))
            .GroupBy(b => b.SlotId.Value);

        foreach (var seat in mine.Where(g => !outcomes.ContainsKey(g.Key)))
        {
            var slot = slots[seat.Key];
            if (seat.Any(b => b.Status == BookingStatus.Confirmed))
            {
                var occurrence = await occurrences.FindBySlotAsync(new FlowOS.Modules.Attendance.Domain.ValueObjects.SlotId(seat.Key), BookingRouteSelector.For(slot).TenantOfPlace, cancellationToken).ConfigureAwait(false);
                if (occurrence?.Parts.Any(p => p.Subject == subject && p.Fulfilment == FlowOS.Modules.Attendance.Domain.ValueObjects.PartFulfilment.NotFulfilled) == true)
                    outcomes[seat.Key] = StudentVisitOutcome.Missed;
            }
            // «скасувала» is the student's own cancellation of a seat they held: not a cancelled class, a move, a payment that ran out or the space's decision.
            else if (slot.Status != ScheduleSlotStatus.Cancelled && seat.Any(b => b.ConfirmedAtUtc is not null && OwnCancellationCodes.Contains(b.CancellationReasonCode)))
            {
                outcomes[seat.Key] = StudentVisitOutcome.Cancelled;
            }
        }

        return [.. outcomes
            .Select(o => (Slot: slots[o.Key], Outcome: o.Value))
            .OrderByDescending(o => o.Slot.ScheduledRange.StartUtc)
            .Select(o => new StudentVisit(o.Slot.Id.Value, o.Slot.ScheduledRange.StartUtc, o.Slot.Title, o.Slot.Location, o.Slot.Format == ClassFormat.Online, o.Outcome))];
    }

    private async Task<PeoplePageDto> GetPageAsync(
        PlatformActorId actorId, PeopleQuery query,
        Func<IServiceProvider, PlatformActorId, CancellationToken, Task<IReadOnlyList<PersonRowDto>>> load,
        CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var people = await load(sp, actorId, cancellationToken).ConfigureAwait(false);
        var counts = new PeopleCountsDto(
            people.Count(p => IsInTeacherList(p.Relations)),
            people.Count(p => p.Relations.HasFlag(PersonRelation.Student)),
            people.Count(p => p.Relations.HasFlag(PersonRelation.Follower)),
            people.Count(p => p.IsHidden),
            people.Count(p => p.IsBlocked),
            people.Count(p => p.Relations.HasFlag(PersonRelation.TeacherWithChannel)));

        var matching = people
            .Where(p => Matches(p, query))
            .OrderByDescending(p => p.LastActAt ?? p.Since ?? DateTimeOffset.MinValue)
            .ThenBy(p => p.ActorId.Value)
            .ToList();

        var page = matching.Skip(Math.Max(0, query.Skip)).Take(Math.Max(1, query.Take)).ToList();
        var rows = await ResolveNamesAsync(sp, page, cancellationToken).ConfigureAwait(false);
        return new PeoplePageDto(rows, matching.Count, counts);
    }

    public Task ExecuteTeacherActionAsync(PlatformActorId teacherId, PlatformActorId personId, PersonAction action, CancellationToken cancellationToken)
        => ExecuteAsync(teacherId, personId, action, LoadComposedAsync, cancellationToken);

    private async Task ExecuteAsync(
        PlatformActorId actorId, PlatformActorId personId, PersonAction action,
        Func<IServiceProvider, PlatformActorId, CancellationToken, Task<IReadOnlyList<PersonRowDto>>> load,
        CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        // The menu is drawn from a snapshot, and a request can arrive that no menu ever offered. Recompute what
        // THIS person allows right now and refuse anything outside it, so the only thing standing between a
        // stale or forged call and a handler is not "whatever that handler happens to check" (BlockFollower on a
        // non-follower would otherwise create a FollowBlock for anyone).
        var current = (await load(sp, actorId, cancellationToken).ConfigureAwait(false))
            .FirstOrDefault(p => p.ActorId == personId);
        if (current is null || !current.Actions.Contains(action))
            throw new InvalidOperationException(DomainErrorCodes.People.ActionNotAvailable);

        switch (action)
        {
            case PersonAction.Hide:
            case PersonAction.Show:
                await sp.GetRequiredService<SetTeacherClientVisibilityHandler>()
                    .HandleAsync(new SetTeacherClientVisibilityCommand(actorId, personId, action == PersonAction.Hide), cancellationToken).ConfigureAwait(false);
                break;
            case PersonAction.BlockFollower:
                await sp.GetRequiredService<BlockFollowerHandler>()
                    .HandleAsync(new BlockFollowerCommand(actorId, personId), cancellationToken).ConfigureAwait(false);
                break;
            case PersonAction.UnblockFollower:
                await sp.GetRequiredService<UnblockFollowerHandler>()
                    .HandleAsync(new UnblockFollowerCommand(actorId, personId), cancellationToken).ConfigureAwait(false);
                break;
            case PersonAction.SeverStudent:
                await sp.GetRequiredService<SeverTeacherEdgeHandler>()
                    .HandleAsync(new SeverTeacherEdgeCommand(actorId, personId), cancellationToken).ConfigureAwait(false);
                break;
            case PersonAction.RevokeChannel:
                // Student seat: the acting person is the STUDENT, the row is the teacher.
                await sp.GetRequiredService<RevokeRelationshipChannelHandler>()
                    .HandleAsync(new RevokeRelationshipChannelCommand(actorId, personId), cancellationToken).ConfigureAwait(false);
                break;
            default:
                throw new InvalidOperationException(DomainErrorCodes.People.ActionNotAvailable);
        }
    }

    // CRM pages are numbered and capped at PageRequest.MaxPageSize, while the list asks for "skip N, take M" (and,
    // after an action, re-reads as many rows as are on screen). So read fixed chunks from the chunk the window
    // starts in and trim — never a silent truncation at the cap.
    private const int SpaceChunk = 20;

    public async Task<PeoplePageDto> GetSpacePeopleAsync(TenantId tenantId, PeopleQuery query, CancellationToken cancellationToken)
    {
        // DEC-279 D27-A2 — a space's lists are for the people who work in it; a person without the role reads an empty list, not an error to probe.
        if (!await _staff.IsStaffOfAsync(tenantId, cancellationToken).ConfigureAwait(false))
            return new PeoplePageDto([], 0, new PeopleCountsDto(0, 0, 0, 0, 0));

        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var search = sp.GetRequiredService<SearchClientsQueryHandler>();

        var followers = await sp.GetRequiredService<CountStudioFollowersHandler>()
            .HandleAsync(new CountStudioFollowersQuery(tenantId), cancellationToken).ConfigureAwait(false);

        var skip = Math.Max(0, query.Skip);
        var take = Math.Max(1, query.Take);
        if (query.Relation != PeopleRelationFilter.Clients)
        {
            var any = await search.HandleAsync(new SearchClientsQuery(tenantId, null, PageRequest.Of(1, 1)), cancellationToken).ConfigureAwait(false);
            return new PeoplePageDto([], followers, new PeopleCountsDto(any.TotalCount, 0, followers, 0, 0));
        }

        var firstChunk = skip / SpaceChunk;
        var chunks = (skip - firstChunk * SpaceChunk + take + SpaceChunk - 1) / SpaceChunk;
        var clients = new List<ClientDto>();
        var total = 0;
        for (var i = 0; i < chunks; i++)
        {
            var page = await search.HandleAsync(new SearchClientsQuery(tenantId, null, PageRequest.Of(firstChunk + i + 1, SpaceChunk)), cancellationToken).ConfigureAwait(false);
            total = page.TotalCount;
            clients.AddRange(page.Items);
            if (page.Items.Count < SpaceChunk) break;
        }

        var window = clients.Skip(skip - firstChunk * SpaceChunk).Take(take).ToList();
        // StudioTime, not UtcNow.Date: validity is decided against the studio's calendar day (#3066).
        var studioToday = DateOnly.FromDateTime(sp.GetRequiredService<StudioTime>().Today);
        var memberships = await sp.GetRequiredService<GetUsableMembershipsForClientsQueryHandler>().HandleAsync(
            new GetUsableMembershipsForClientsQuery(tenantId, [.. window.Select(c => new MembershipClientId(c.Id))], studioToday),
            cancellationToken).ConfigureAwait(false);
        // The same lookup the «Клієнти» feed cell already makes for the same clients (ClientsFeedSource): a linked
        // account's picture, for the page being drawn only.
        var faces = await sp.GetRequiredService<IPersonAvatarClient>()
            .GetManyAsync([.. window.Where(c => c.LinkedActorId.HasValue).Select(c => new PlatformActorId(c.LinkedActorId!.Value))], cancellationToken)
            .ConfigureAwait(false);
        var rows = ComposeSpace(window, memberships, faces);
        return new PeoplePageDto(rows, total, new PeopleCountsDto(total, 0, followers, 0, 0));
    }

    public async Task<StudentNextClass?> GetTeacherStudentNextClassAsync(PlatformActorId teacherId, PlatformActorId studentId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var bookings = await sp.GetRequiredService<IBookingRepository>().FindByActorSubjectAsync(studentId, cancellationToken).ConfigureAwait(false);
        var slotIds = bookings.Where(b => b.Status != BookingStatus.Cancelled).Select(b => b.SlotId.Value).ToList();
        var next = await sp.GetRequiredService<IOwnedUpcomingClassReader>().GetSoonestAsync(teacherId, slotIds, now, cancellationToken).ConfigureAwait(false);
        if (next is null)
            return null;

        return new StudentNextClass(next.StartUtc, next.Title, next.SlotId, next.Place, next.Online);
    }

    public async Task<StudentLastPayment?> GetTeacherStudentLastPaymentAsync(PlatformActorId teacherId, PlatformActorId studentId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var payments = await scope.ServiceProvider.GetRequiredService<GetPayeePaymentsInWindowQueryHandler>()
            .HandleAsync(new GetPayeePaymentsInWindowQuery(ConnectionOwner.Practitioner(teacherId), now.AddYears(-1), now), cancellationToken).ConfigureAwait(false);

        var paid = payments
            .Where(p => p.ClientId == studentId.Value && p.Status is nameof(PaymentStatus.Completed) or nameof(PaymentStatus.Accepted))
            .Select(p => (p.AmountKopecks, At: p.AcceptedAt ?? p.CompletedAt ?? p.CreatedAt))
            .OrderByDescending(p => p.At)
            .FirstOrDefault();
        return paid.AmountKopecks > 0 ? new StudentLastPayment(paid.AmountKopecks, paid.At) : null;
    }

    public async Task<string?> GetTeacherStudentNoteAsync(PlatformActorId teacherId, PlatformActorId studentId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<GetTeacherClientNoteHandler>()
            .HandleAsync(new GetTeacherClientNoteQuery(teacherId, studentId), cancellationToken).ConfigureAwait(false);
    }

    public async Task SetTeacherStudentNoteAsync(PlatformActorId teacherId, PlatformActorId studentId, string? note, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        // Like every teacher action on a person (PEOPLE-004): only someone who is in this teacher's list.
        var inList = (await LoadComposedAsync(sp, teacherId, cancellationToken).ConfigureAwait(false)).Any(p => p.ActorId == studentId && IsInTeacherList(p.Relations));
        if (!inList)
            throw new InvalidOperationException(DomainErrorCodes.People.ActionNotAvailable);

        await sp.GetRequiredService<SetTeacherClientNoteHandler>()
            .HandleAsync(new SetTeacherClientNoteCommand(teacherId, studentId, note), cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<PlanChoice>> GetTeacherPlanChoicesAsync(PlatformActorId teacherId, PlatformActorId studentId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var own = PlanOwner.Practitioner(teacherId);
        var plans = await sp.GetRequiredService<GetOwnedLearningPathsQueryHandler>()
            .HandleAsync(new GetOwnedLearningPathsQuery(own, LearningPathStatus.Published, PageRequest.Of(1, 500)), cancellationToken).ConfigureAwait(false);
        if (plans.Items.Count == 0)
            return [];

        var enrollments = await sp.GetRequiredService<GetEnrollmentsForSubjectsQueryHandler>()
            .HandleAsync(new GetEnrollmentsForSubjectsQuery([EnrollmentSubject.OfActor(studentId)]), cancellationToken).ConfigureAwait(false);
        var on = enrollments.Where(e => e.PlanOwner == own && e.Status == nameof(EnrollmentStatus.Active)).Select(e => e.LearningPathId).ToHashSet();

        // #11449 — the sheet reads titles, so it lists them by title (the 500 the plans are cut to are still the newest).
        return [.. plans.Items.Where(p => p.Audience is null || p.Audience == EnrollmentSubject.OfActor(studentId)).Select(p => new PlanChoice(p.Id, p.Title, p.StepCount, on.Contains(p.Id))).ByName(c => c.Title, c => c.PathId)];
    }

    public async Task EnrolTeacherStudentIntoPlanAsync(PlatformActorId teacherId, PlatformActorId studentId, Guid learningPathId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        // DEC-435 (owner 10.12, #12528): a person on the teacher's own «Мої учні» may be enrolled without an open channel;
        // a personal plan is made from that list, and its student cannot start it from a public page. Anyone else still needs the open TeacherStudentEdge (DEC-146 item 4).
        var listed = (await LoadComposedAsync(sp, teacherId, cancellationToken).ConfigureAwait(false))
            .Any(p => p.ActorId == studentId && TeacherStudentSegments.MayEnrolWithoutChannel(p));
        if (listed)
        {
            await sp.GetRequiredService<EnrolStudentHandler>().HandleAsync(
                new EnrolStudentCommand(PlanOwner.Practitioner(teacherId), new LearningPathId(learningPathId), EnrollmentSubject.OfActor(studentId)),
                cancellationToken).ConfigureAwait(false);
            return;
        }

        await sp.GetRequiredService<FlowOS.Web.LearningPaths.IEnrollmentClient>()
            .EnrolIntoTeacherPlanAsync(teacherId, learningPathId, studentId, cancellationToken).ConfigureAwait(false);
    }

    public async Task<string?> GetTeacherStudentPhoneAsync(PlatformActorId teacherId, PlatformActorId studentId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var permission = await sp.GetRequiredService<GetStudentContactForTeacherHandler>()
            .HandleAsync(new GetStudentContactForTeacherQuery(teacherId, studentId), cancellationToken).ConfigureAwait(false);
        if (!permission.Phone)
            return null;

        var account = await sp.GetRequiredService<UserManager<FlowOSUser>>().FindByIdAsync(studentId.Value.ToString()).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(account?.PhoneNumber))
            return null;

        await sp.GetRequiredService<RecordPlatformContactDisclosureHandler>()
            .HandleAsync(new RecordPlatformContactDisclosureCommand(teacherId, studentId), cancellationToken).ConfigureAwait(false);
        return account.PhoneNumber;
    }

    public async Task ExecuteSpaceActionAsync(TenantId tenantId, Guid clientId, PersonAction action, CancellationToken cancellationToken)
    {
        if (!await _staff.IsStaffOfAsync(tenantId, cancellationToken).ConfigureAwait(false))
            throw new UnauthorizedAccessException("people.staff_required");

        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        // Same rule as the person lenses: the menu is a snapshot, so what this client allows is re-derived now.
        var current = await sp.GetRequiredService<GetClientQueryHandler>()
            .HandleAsync(new GetClientQuery(tenantId, new ClientId(clientId)), cancellationToken).ConfigureAwait(false);
        if (current is null || !SpaceActions(current).Contains(action))
            throw new InvalidOperationException(DomainErrorCodes.People.ActionNotAvailable);

        switch (action)
        {
            case PersonAction.Deactivate:
                await sp.GetRequiredService<InactivateClientHandler>()
                    .HandleAsync(new InactivateClientCommand(tenantId, new ClientId(clientId)), cancellationToken).ConfigureAwait(false);
                break;
            case PersonAction.Activate:
                await sp.GetRequiredService<ReactivateClientHandler>()
                    .HandleAsync(new ReactivateClientCommand(tenantId, new ClientId(clientId)), cancellationToken).ConfigureAwait(false);
                break;
            case PersonAction.BlockClient:
                await sp.GetRequiredService<BlockClientHandler>()
                    .HandleAsync(new BlockClientCommand(tenantId, new ClientId(clientId)), cancellationToken).ConfigureAwait(false);
                break;
            case PersonAction.UnblockClient:
                await sp.GetRequiredService<UnblockClientHandler>()
                    .HandleAsync(new UnblockClientCommand(tenantId, new ClientId(clientId)), cancellationToken).ConfigureAwait(false);
                break;
            default:
                throw new InvalidOperationException(DomainErrorCodes.People.ActionNotAvailable);
        }
    }

    // A blocked client can only be unblocked: Inactivate/Reactivate refuse a blocked client, so the block is lifted
    // by its own act and the row offers nothing else meanwhile.
    private static IReadOnlyList<PersonAction> SpaceActions(ClientDto c) => c.IsErased
        ? []
        : c.Status switch
        {
            nameof(ClientStatus.Active) => [PersonAction.Deactivate, PersonAction.BlockClient],
            nameof(ClientStatus.Inactive) => [PersonAction.Activate, PersonAction.BlockClient],
            nameof(ClientStatus.Blocked) => [PersonAction.UnblockClient],
            _ => [],
        };

    // PEOPLE-002: no contact data in a row — name and the relationship's own facts only.
    internal static IReadOnlyList<PersonRowDto> ComposeSpace(
        IReadOnlyList<ClientDto> clients, IReadOnlyDictionary<Guid, MembershipDto>? memberships = null,
        IReadOnlyDictionary<Guid, string>? faces = null) =>
        [.. clients.Select(c => new PersonRowDto(
            c.LinkedActorId is { } actor ? new PlatformActorId(actor) : default,
            c.IsErased ? string.Empty : $"{c.FirstName} {c.LastName}".Trim(),
            AvatarUrl: c.LinkedActorId is { } linked && faces is not null && faces.TryGetValue(linked, out var face) ? MediaUrl(face) : null,
            PersonRelation.Client,
            IsHidden: false,
            IsBlocked: c.Status == nameof(ClientStatus.Blocked),
            ChannelOpen: false,
            c.RelationshipStartedAt == default ? null : c.RelationshipStartedAt,
            LastActAt: null,
            ActCount: 0,
            SpaceActions(c),
            c.Id,
            IsInactive: c.Status == nameof(ClientStatus.Inactive),
            IsUnlinked: c.LinkedActorId is null,
            MembershipPlan: memberships is not null && memberships.TryGetValue(c.Id, out var m) ? m.PlanName : null,
            MembershipUntil: memberships is not null && memberships.TryGetValue(c.Id, out var mu) ? DateOnly.FromDateTime(mu.ValidUntil.UtcDateTime) : null))];

    private static async Task<IReadOnlyList<PersonRowDto>> LoadComposedAsync(
        IServiceProvider sp, PlatformActorId teacherId, CancellationToken cancellationToken)
    {
        var clients = await sp.GetRequiredService<GetClientRelationshipsForTeacherHandler>()
            .HandleAsync(new GetClientRelationshipsForTeacherQuery(teacherId, IncludeHidden: true), cancellationToken).ConfigureAwait(false);
        // Edge facts (since, channel) come from the «Учні» feed's own query. It applies no filter beyond the
        // teacher and a Take (EfEdgeRepository.GetRecentStudentsForTeacherAsync), so int.MaxValue returns every
        // edge — this is the management list, not a feed window.
        var students = await sp.GetRequiredService<GetNewStudentsForTeacherHandler>()
            .HandleAsync(new GetNewStudentsForTeacherQuery(teacherId, int.MaxValue), cancellationToken).ConfigureAwait(false);
        var followers = await sp.GetRequiredService<GetFollowersHandler>()
            .HandleAsync(new GetFollowersQuery(teacherId), cancellationToken).ConfigureAwait(false);
        var blocked = await sp.GetRequiredService<IEdgeRepository>()
            .GetBlockedByActorAsync(teacherId, cancellationToken).ConfigureAwait(false);

        var rows = Compose(clients, students, followers, blocked);
        rows = await WithClassesAsync(sp, teacherId, rows, cancellationToken).ConfigureAwait(false);
        rows = await WithPlansAsync(sp, teacherId, rows, cancellationToken).ConfigureAwait(false);
        rows = await WithContactSharedAsync(sp, teacherId, rows, cancellationToken).ConfigureAwait(false);
        return await WithAwaitingPaymentAsync(sp, teacherId, rows, cancellationToken).ConfigureAwait(false);
    }

    private const int ClassLookupChunk = 500;

    // D27-T2/T3, DEC-278: where a person comes to the teacher and WHEN are not on the chain row. The occurrence of an act says which class it was; the class says when it is held,
    // whose it is and where, and the tenant of the venue says its name. A class the teacher rents a hall for is «оренда», not the hall's «студія».
    // #13617 — the chain dates an act by the seal, so a class marked a day later read as that day's visit; the first and the last visit are the class's own times.
    private static async Task<IReadOnlyList<PersonRowDto>> WithClassesAsync(
        IServiceProvider sp, PlatformActorId teacherId, IReadOnlyList<PersonRowDto> rows, CancellationToken cancellationToken)
    {
        var acts = await sp.GetRequiredService<ITeacherClientRepository>().ListActsByTeacherAsync(teacherId, cancellationToken).ConfigureAwait(false);
        if (acts.Count == 0)
            return rows;

        var slotOf = new Dictionary<Guid, Guid>();
        var origins = new Dictionary<Guid, SlotOrigin>();
        var slotHandler = sp.GetRequiredService<GetOccurrenceSlotsQueryHandler>();
        var originReader = sp.GetRequiredService<ISlotOriginReader>();
        // One chunk at a time: the reads share the scope's contexts (ADR-0014).
        foreach (var chunk in acts.Select(a => a.OccurrenceRef).Distinct().Chunk(ClassLookupChunk))
        {
            foreach (var (occurrence, slot) in await slotHandler.HandleAsync(new GetOccurrenceSlotsQuery(chunk), cancellationToken).ConfigureAwait(false))
                slotOf[occurrence] = slot;
        }

        foreach (var chunk in slotOf.Values.Distinct().Chunk(ClassLookupChunk))
        {
            foreach (var (slot, origin) in await originReader.GetOriginsAsync(chunk, cancellationToken).ConfigureAwait(false))
                origins[slot] = origin;
        }

        var visits = VisitsByClass(acts, slotOf, origins);
        var tenants = sp.GetRequiredService<ITenantRepository>();
        var names = new Dictionary<Guid, string?>();
        foreach (var tenant in visits.Values.Select(v => v.LastClass?.TenantId).OfType<Guid>().Distinct())
            names[tenant] = (await tenants.FindAsync(new TenantId(tenant), cancellationToken).ConfigureAwait(false))?.Name;

        return [.. rows.Select(r =>
        {
            if (!visits.TryGetValue(r.ActorId.Value, out var visit))
                return r;

            var dated = r with { Since = r.Since is { } since && since < visit.First ? since : visit.First, LastActAt = visit.Last };
            if (visit.LastClass is not { } origin)
                return dated;

            var place = origin.TenantId is { } venue ? names.GetValueOrDefault(venue) : null;
            return dated with { Source = SourceOf(origin), PlaceName = string.IsNullOrWhiteSpace(place) ? null : place };
        })];
    }

    // The first and the last visit of each person by the time of the class, and the latest class itself. An act whose class cannot be read keeps its own date.
    internal static IReadOnlyDictionary<Guid, (DateTimeOffset First, DateTimeOffset Last, SlotOrigin? LastClass)> VisitsByClass(
        IReadOnlyList<TeacherClientActRef> acts, IReadOnlyDictionary<Guid, Guid> slotOf, IReadOnlyDictionary<Guid, SlotOrigin> origins) =>
        acts.Select(a =>
            {
                var origin = slotOf.TryGetValue(a.OccurrenceRef, out var slot) ? origins.GetValueOrDefault(slot) : null;
                return (Client: a.ClientActorId.Value, At: origin?.StartUtc ?? a.RecordedAtUtc, Class: origin);
            })
            .GroupBy(v => v.Client)
            .ToDictionary(g => g.Key, g => (g.Min(v => v.At), g.Max(v => v.At), g.MaxBy(v => v.At).Class));

    // D27-T6, DEC-276 G1: only the teacher's OWN plan — a plan whose owner is this practitioner and whose subject is the person as a platform actor. A studio's plan the person follows is the studio's data
    // and is not read here. The latest active enrolment decides the numbers.
    private static async Task<IReadOnlyList<PersonRowDto>> WithPlansAsync(
        IServiceProvider sp, PlatformActorId teacherId, IReadOnlyList<PersonRowDto> rows, CancellationToken cancellationToken)
    {
        var people = rows.Where(r => r.ActorId != default).Select(r => EnrollmentSubject.OfActor(r.ActorId)).ToList();
        if (people.Count == 0)
            return rows;

        var enrollments = await sp.GetRequiredService<GetEnrollmentsForSubjectsQueryHandler>()
            .HandleAsync(new GetEnrollmentsForSubjectsQuery(people), cancellationToken).ConfigureAwait(false);
        var own = PlanOwner.Practitioner(teacherId);
        var latest = enrollments
            .Where(e => e.PlanOwner == own && e.Status == nameof(EnrollmentStatus.Active))
            .GroupBy(e => e.Subject.Id)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(e => e.EnrolledAt).First());

        var paths = sp.GetRequiredService<ILearningPathRepository>();
        var titles = new Dictionary<Guid, string?>();
        foreach (var pathId in latest.Values.Select(e => e.LearningPathId).Distinct())
            titles[pathId] = (await paths.FindAsync(new LearningPathId(pathId), own, cancellationToken).ConfigureAwait(false))?.Title;

        return [.. rows.Select(r => latest.TryGetValue(r.ActorId.Value, out var e) ? r with { Plan = new PlanProgress(e.RequiredComplete, e.RequiredTotal, titles.GetValueOrDefault(e.LearningPathId), e.LearningPathId) } : r)];
    }

    // PEOPLE-005. Only a person whose channel is open can have shared anything, so the permission read runs for those rows alone.
    private static async Task<IReadOnlyList<PersonRowDto>> WithContactSharedAsync(
        IServiceProvider sp, PlatformActorId teacherId, IReadOnlyList<PersonRowDto> rows, CancellationToken cancellationToken)
    {
        var handler = sp.GetRequiredService<GetStudentContactForTeacherHandler>();
        var result = new List<PersonRowDto>(rows.Count);
        foreach (var row in rows)
        {
            var shared = row.ChannelOpen && row.ActorId != default
                && !(await handler.HandleAsync(new GetStudentContactForTeacherQuery(teacherId, row.ActorId), cancellationToken).ConfigureAwait(false)).IsEmpty;
            result.Add(shared ? row with { ContactShared = true } : row);
        }

        return result;
    }

    // PEOPLE-006. The payee-scoped read holds exactly the orders owed to this practitioner — the classes they own, in a hall of their own, a rented one or online; a studio's class is the studio's payee
    // and is not in it. An order whose payer is a person with an account names them as a platform actor.
    private static async Task<IReadOnlyList<PersonRowDto>> WithAwaitingPaymentAsync(
        IServiceProvider sp, PlatformActorId teacherId, IReadOnlyList<PersonRowDto> rows, CancellationToken cancellationToken)
    {
        var debts = await sp.GetRequiredService<GetOutstandingOrdersByPayeeInWindowQueryHandler>()
            .HandleAsync(new GetOutstandingOrdersByPayeeInWindowQuery(ConnectionOwner.Practitioner(teacherId), new DateTimeOffset(2000, 1, 1, 0, 0, 0, TimeSpan.Zero), new DateTimeOffset(2100, 1, 1, 0, 0, 0, TimeSpan.Zero)), cancellationToken).ConfigureAwait(false);
        var owing = debts.Where(d => d.ClientKind == PaymentClientKind.PlatformActor).Select(d => d.ClientId).ToHashSet();

        return owing.Count == 0 ? rows : [.. rows.Select(r => owing.Contains(r.ActorId.Value) ? r with { AwaitingPayment = true } : r)];
    }

    internal static PersonSource SourceOf(SlotOrigin origin) => origin switch
    {
        { OwnerKind: SlotOwnerKind.Studio } => PersonSource.Studio,
        { TenantId: not null } => PersonSource.Rental,
        { Format: ClassFormat.Online } => PersonSource.Online,
        _ => PersonSource.InPerson,
    };

    // One row per PlatformActorId (a person both client and student of the same teacher is ONE row with two
    // relation flags, merged in the view only — DEC-097 ruling 5). A FollowBlock whose FollowEdge is gone
    // still yields a row, so a blocked actor who unfollowed can be found and unblocked.
    internal static IReadOnlyList<PersonRowDto> Compose(
        IReadOnlyList<ClientRelationshipSummary> clients,
        IReadOnlyList<RecentStudentEdge> students,
        IReadOnlyList<PlatformActorId> followers,
        IReadOnlyList<PlatformActorId> blocked)
    {
        var byId = new Dictionary<Guid, Accumulator>();
        Accumulator For(PlatformActorId id)
        {
            if (!byId.TryGetValue(id.Value, out var acc)) byId[id.Value] = acc = new Accumulator(id);
            return acc;
        }

        foreach (var c in clients)
        {
            var a = For(c.ClientActorId);
            a.Relations |= PersonRelation.Client;
            a.Label = c.DisplayLabel;
            a.IsHidden = c.Hidden;
            a.ActCount = c.ActCount;
            a.Since = Earlier(a.Since, c.RelationshipStartedAt);
            a.LastActAt = c.LastActAt;
        }

        foreach (var s in students)
        {
            var a = For(s.StudentId);
            a.Relations |= PersonRelation.Student;
            a.ChannelOpen = s.IsChannelOpen;
            a.Since = Earlier(a.Since, s.EstablishedAt);
        }

        foreach (var f in followers)
            For(f).Relations |= PersonRelation.Follower;

        foreach (var b in blocked)
            For(b).IsBlocked = true;

        return [.. byId.Values.Select(a => a.ToRow())];
    }

    // Owner 12.12, #12721: a person who accepted the teacher's invitation holds an edge and no act yet, so the chain gives them no Client flag;
    // the teacher's own list is still theirs — the invitation and the consent are a bond stronger than a booking.
    internal static bool IsInTeacherList(PersonRelation relations) => relations.HasFlag(PersonRelation.Client) || relations.HasFlag(PersonRelation.Student);

    private static bool Matches(PersonRowDto p, PeopleQuery q) => q.State switch
    {
        PeopleStateFilter.Hidden => p.IsHidden,
        PeopleStateFilter.Blocked => p.IsBlocked,
        _ => q.Relation switch
        {
            PeopleRelationFilter.Clients => IsInTeacherList(p.Relations),
            PeopleRelationFilter.Students => p.Relations.HasFlag(PersonRelation.Student),
            PeopleRelationFilter.Teachers => p.Relations.HasFlag(PersonRelation.TeacherWithChannel),
            _ => p.Relations.HasFlag(PersonRelation.Follower),
        },
    };

    // `AvatarRef` is a media KEY («p.595b…»), not a URL — handed to an <img> as it is, it 404s and the row shows nothing
    // at all, which is how the first version of #7154 «drew avatars» that never loaded. Media is served under /media/.
    private static string? MediaUrl(string? mediaRef) => string.IsNullOrEmpty(mediaRef) ? null : $"/media/{mediaRef}";

    private static DateTimeOffset? Earlier(DateTimeOffset? current, DateTimeOffset candidate) =>
        current is { } c && c <= candidate ? c : candidate;

    // Names only for the page being drawn, never the whole list (the follower surface this replaces resolved
    // one profile per follower, per load). Per PEOPLE-003 each row takes its name from its own source: a student
    // from StudentProfile, then the teacher's private chain label, then — for a follower — whichever profile the
    // follower holds.
    internal static async Task<IReadOnlyList<PersonRowDto>> ResolveNamesAsync(
        IServiceProvider sp, IReadOnlyList<PersonRowDto> page, CancellationToken cancellationToken)
    {
        if (page.Count == 0) return [];

        var students = sp.GetRequiredService<IStudentClient>();
        var practitioners = sp.GetRequiredService<IPractitionerClient>();
        var faces = await sp.GetRequiredService<IPersonAvatarClient>()
            .GetManyAsync([.. page.Select(p => p.ActorId)], cancellationToken).ConfigureAwait(false);

        var rows = new List<PersonRowDto>(page.Count);
        foreach (var p in page)
        {
            // A blocked actor with no relation left (they unfollowed) is named like a follower: the teacher has to
            // be able to tell whom they are unblocking.
            var isTeacher = p.Relations.HasFlag(PersonRelation.TeacherWithChannel);
            var needsProfile = !isTeacher && (p.Relations.HasFlag(PersonRelation.Student)
                || (string.IsNullOrWhiteSpace(p.DisplayName)
                    && (p.Relations.HasFlag(PersonRelation.Follower) || p.Relations == PersonRelation.None)));
            var studentName = needsProfile
                ? (await students.GetOwnProfileAsync(p.ActorId, cancellationToken).ConfigureAwait(false))?.DisplayName
                : null;

            var name = p.Relations.HasFlag(PersonRelation.Student) && !string.IsNullOrWhiteSpace(studentName)
                ? studentName
                : p.DisplayName;
            if (string.IsNullOrWhiteSpace(name) && isTeacher)
                name = (await practitioners.GetOwnProfileAsync(p.ActorId, cancellationToken).ConfigureAwait(false))?.DisplayName ?? string.Empty;
            else if (string.IsNullOrWhiteSpace(name) && needsProfile)
            {
                name = !string.IsNullOrWhiteSpace(studentName)
                    ? studentName
                    : (await practitioners.GetOwnProfileAsync(p.ActorId, cancellationToken).ConfigureAwait(false))?.DisplayName ?? string.Empty;
            }

            rows.Add(p with { DisplayName = name, AvatarUrl = MediaUrl(faces.GetValueOrDefault(p.ActorId.Value)) });
        }

        return rows;
    }

    private sealed class Accumulator(PlatformActorId id)
    {
        public PersonRelation Relations;
        public string? Label;
        public bool IsHidden;
        public bool IsBlocked;
        public bool ChannelOpen;
        public DateTimeOffset? Since;
        public DateTimeOffset? LastActAt;
        public int ActCount;

        public PersonRowDto ToRow()
        {
            var actions = new List<PersonAction>();
            if (Relations.HasFlag(PersonRelation.Client))
                actions.Add(IsHidden ? PersonAction.Show : PersonAction.Hide);
            if (IsBlocked)
                actions.Add(PersonAction.UnblockFollower);
            else if (Relations.HasFlag(PersonRelation.Follower))
                actions.Add(PersonAction.BlockFollower);
            if (Relations.HasFlag(PersonRelation.Student))
                actions.Add(PersonAction.SeverStudent);
            if (Relations.HasFlag(PersonRelation.TeacherWithChannel))
                actions.Add(PersonAction.RevokeChannel);

            return new PersonRowDto(
                id, Label ?? string.Empty, AvatarUrl: null, Relations, IsHidden, IsBlocked, ChannelOpen,
                Since, LastActAt, ActCount, actions);
        }
    }
}
