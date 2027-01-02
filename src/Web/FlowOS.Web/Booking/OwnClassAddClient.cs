// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.Booking.Domain.Entities;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.Entities;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.People;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using BookingSlotId = FlowOS.Modules.Booking.Domain.ValueObjects.SlotId;
using BookingSubjectKind = FlowOS.Modules.Booking.Domain.ValueObjects.BookingSubjectKind;
using CrmClientId = FlowOS.Modules.CRM.Domain.ValueObjects.ClientId;

namespace FlowOS.Web.Booking;

// #11577 layer 1 (D52-X43, board EventOwnerSolo) — «+ Додати» of the teacher's OWN class (OwnClass: no studio, or a rented hall, #11698). They are its host, and the people they can add are THEIR OWN students
// (the teacher lens of IPeopleClient), never a space's client base. A booking of such a class carries no CRM client — its subject is the person — so the booking goes through
// ActorSlotBooker, the one door of the actor route, with the student as the participant. The caller is checked here, on the server: the control being hidden is not the gate (#9891).
// LeaderAddClient hands the studio-less class to this client, so the sheet that draws «Мої учні» is the same one; there is no phone door (a person with no account is a later layer).
public interface IOwnClassAddClient
{
    Task<string?> GetRefusalAsync(Guid slotId, PlatformActorId caller, CancellationToken cancellationToken);

    Task<LeaderAddOptions> GetOptionsAsync(Guid slotId, PlatformActorId caller, string? search, CancellationToken cancellationToken);

    Task<LeaderAddResult> AddStudentsAsync(Guid slotId, PlatformActorId caller, IReadOnlyCollection<Guid> studentActorIds, CancellationToken cancellationToken);
}

public sealed class OwnClassAddClient : IOwnClassAddClient
{
    // The teacher's list is read whole and filtered here by name, as LeaderAddClient does.
    private const int StudentWindow = 500;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly TimeProvider _clock;
    private readonly ILogger<OwnClassAddClient> _logger;

    public OwnClassAddClient(IServiceScopeFactory scopeFactory, TimeProvider clock, ILogger<OwnClassAddClient> logger)
    {
        _scopeFactory = scopeFactory;
        _clock = clock;
        _logger = logger;
    }

    public async Task<string?> GetRefusalAsync(Guid slotId, PlatformActorId caller, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return (await CheckAsync(scope.ServiceProvider, slotId, caller, cancellationToken).ConfigureAwait(false)).Refusal;
    }

    public async Task<LeaderAddOptions> GetOptionsAsync(Guid slotId, PlatformActorId caller, string? search, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var check = await CheckAsync(sp, slotId, caller, cancellationToken).ConfigureAwait(false);
        if (check.Refusal is { } refusal)
            return LeaderAddOptions.Refused(refusal);

        var own = await OwnStudentsAsync(sp, caller, cancellationToken).ConfigureAwait(false);
        var term = search?.Trim();
        var students = own.Values
            .Where(r => string.IsNullOrEmpty(term) || r.DisplayName.Contains(term, StringComparison.CurrentCultureIgnoreCase))
            .OrderBy(r => r.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .Select(r => new LeaderAddStudent(r.ActorId.Value, r.DisplayName, r.AvatarUrl, r.ActCount, r.Since, check.Booked.Contains(r.ActorId.Value)))
            .ToList();

        return new LeaderAddOptions(null, string.Empty, check.SeatsLeft, students, PhoneAllowed: false);
    }

    public async Task<LeaderAddResult> AddStudentsAsync(
        Guid slotId, PlatformActorId caller, IReadOnlyCollection<Guid> studentActorIds, CancellationToken cancellationToken)
    {
        if (studentActorIds.Count == 0)
            return LeaderAddResult.Refused(DomainErrorCodes.LeaderAdd.NothingChosen);

        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var check = await CheckAsync(sp, slotId, caller, cancellationToken).ConfigureAwait(false);
        if (check.Refusal is { } refusal)
            return LeaderAddResult.Refused(refusal);

        var own = await OwnStudentsAsync(sp, caller, cancellationToken).ConfigureAwait(false);
        var booker = sp.GetRequiredService<ActorSlotBooker>();
        var lines = new List<LeaderAddLine>();
        foreach (var id in studentActorIds.Distinct())
        {
            // The server never books someone the teacher could not have picked from her own list.
            if (!own.TryGetValue(id, out var row))
            {
                lines.Add(new LeaderAddLine(id, string.Empty, false, ErrorCode: DomainErrorCodes.LeaderAdd.StudentNotInList));
                continue;
            }

            if (check.Booked.Contains(id))
            {
                lines.Add(new LeaderAddLine(id, row.DisplayName, false, AlreadyBooked: true, ErrorCode: DomainErrorCodes.Booking.DuplicateActiveBooking));
                continue;
            }

            try
            {
                await booker.BookAsync(check.Slot!, new PlatformActorId(id), BookingAuthor.Host, bookerIsSlotInstructor: false, cancellationToken).ConfigureAwait(false);
                lines.Add(new LeaderAddLine(id, row.DisplayName, true));
            }
            catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Booking.DuplicateActiveBooking)
            {
                lines.Add(new LeaderAddLine(id, row.DisplayName, false, AlreadyBooked: true, ErrorCode: ex.Message));
            }
            catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
            {
                _logger.LogInformation("Own-class add for slot {SlotId} refused: {Code}", slotId, ex.Message);
                lines.Add(new LeaderAddLine(id, row.DisplayName, false, ErrorCode: ex.Message));
            }
        }

        return new LeaderAddResult(null, lines);
    }

    private readonly record struct Check(string? Refusal, ScheduleSlot? Slot = null, int SeatsLeft = 0, IReadOnlySet<Guid>? BookedSet = null)
    {
        public IReadOnlySet<Guid> Booked => BookedSet ?? new HashSet<Guid>();
    }

    // Who may add: the practitioner whose own class it is, before it starts, neither a draft nor cancelled, with a seat left. Every other caller gets the answer of a class that does not
    // exist, so it never confirms the class is there.
    private async Task<Check> CheckAsync(IServiceProvider sp, Guid slotId, PlatformActorId caller, CancellationToken cancellationToken)
    {
        var slot = await sp.GetRequiredService<IScheduleSlotRepository>().FindByIdAsync(new ScheduleSlotId(slotId), cancellationToken).ConfigureAwait(false);
        if (slot is null || !OwnClass.IsOf(slot, caller, sp.GetRequiredService<IReleaseFlagGate>()))
            return new Check(DomainErrorCodes.LeaderAdd.NotLeader);

        if (slot.Status == ScheduleSlotStatus.Cancelled)
            return new Check(DomainErrorCodes.LeaderAdd.ClassCancelled);
        if (slot.Status == ScheduleSlotStatus.Draft)
            return new Check(DomainErrorCodes.LeaderAdd.NotLeader);
        if (_clock.GetUtcNow() >= slot.ScheduledRange.StartUtc)
            return new Check(DomainErrorCodes.LeaderAdd.ClassStarted);

        var entries = await sp.GetRequiredService<GetVenuelessClassRosterHandler>()
            .HandleAsync(new GetVenuelessClassRosterQuery(new BookingSlotId(slotId), slot.TenantId), cancellationToken).ConfigureAwait(false);
        var booked = entries.Select(e => e.ParticipantActorId).ToHashSet();
        if (slot.TenantId is { } place)
            booked.UnionWith(await LinkedClientsBookedAsync(sp, place, slotId, cancellationToken).ConfigureAwait(false));
        // The seat rule of the door that books (CreateVenuelessBookingHandler): a confirmed booking or an open invitation holds a seat, and for a hybrid class only the hall's — an online attendee takes none, unless the class is one seat (#14124).
        var repository = sp.GetRequiredService<IBookingRepository>();
        var slotKey = new BookingSlotId(slotId);
        var confirmed = slot.Format == ClassFormat.Hybrid && slot.EventType != ScheduleEventType.Individual
            ? await repository.CountConfirmedInPersonForSlotsAsync([slotKey], cancellationToken).ConfigureAwait(false)
            : await repository.CountConfirmedForSlotsAsync([slotKey], cancellationToken).ConfigureAwait(false);
        var held = await repository.CountHeldInvitationsForSlotsAsync([slotKey], _clock.GetUtcNow(), cancellationToken).ConfigureAwait(false);
        var taken = confirmed.GetValueOrDefault(slotKey) + held.GetValueOrDefault(slotKey);
        var seatsLeft = Math.Max(0, (slot.Capacity ?? 0) - taken);
        return seatsLeft == 0
            ? new Check(DomainErrorCodes.Booking.ClassIsFull, slot, 0, booked)
            : new Check(null, slot, seatsLeft, booked);
    }

    // #11698 — a class in a rented hall may still hold seats booked as the studio's clients (before the flag): such a person is not booked a second time. Only their account ids are read, nothing is shown.
    private static async Task<IReadOnlyList<Guid>> LinkedClientsBookedAsync(IServiceProvider sp, TenantId place, Guid slotId, CancellationToken cancellationToken)
    {
        var clientIds = (await sp.GetRequiredService<IBookingRepository>().GetBySlotAsync(place, new BookingSlotId(slotId), cancellationToken).ConfigureAwait(false))
            .Where(b => b.SubjectKind == BookingSubjectKind.Client && b.Status != BookingStatus.Cancelled)
            .Select(b => new CrmClientId(b.SubjectId))
            .ToList();
        if (clientIds.Count == 0)
            return [];

        var clients = await sp.GetRequiredService<IClientRepository>().GetByIdsAsync(place, clientIds, cancellationToken).ConfigureAwait(false);
        return [.. clients.Where(c => c.LinkedActorId is not null).Select(c => c.LinkedActorId!.Value.Value)];
    }

    // Her own people are the two relations the teacher lens keeps: clients she added, and students — the people who booked one of her classes and so hold a teacher–student edge with her (found live as
    // vstand.solo: a person who had booked her class was a «student», not a «client», and the list that read only clients said «nobody»). One person may be both, so the two reads are merged by actor.
    private static async Task<Dictionary<Guid, PersonRowDto>> OwnStudentsAsync(IServiceProvider sp, PlatformActorId caller, CancellationToken cancellationToken)
    {
        var people = sp.GetRequiredService<IPeopleClient>();
        var own = new Dictionary<Guid, PersonRowDto>();
        foreach (var relation in new[] { PeopleRelationFilter.Clients, PeopleRelationFilter.Students })
        {
            var page = await people.GetTeacherPeopleAsync(caller, new PeopleQuery(relation, PeopleStateFilter.All, 0, StudentWindow), cancellationToken).ConfigureAwait(false);
            foreach (var row in page.Rows.Where(r => !r.IsHidden && !r.IsBlocked && r.ActorId != caller))
                own.TryAdd(row.ActorId.Value, row);
        }

        return own;
    }
}
