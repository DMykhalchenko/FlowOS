// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Domain.ValueObjects;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Attendance;
using FlowOS.Web.People;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using ClientOrigin = FlowOS.Modules.CRM.Domain.ValueObjects.ClientOrigin;
using CrmClientId = FlowOS.Modules.CRM.Domain.ValueObjects.ClientId;

namespace FlowOS.Web.Booking;

// D52-E10 (#9904) — the leader of a class held in a space where they are NOT the host adds people to it from their OWN list («Мої учні») or
// by name and phone («За телефоном»). The caller is checked here, on the server: the control being hidden is not the gate (#9891).
//
// The leader never sees the space's client base. This client reads the leader's own people (IPeopleClient teacher lens), marks which of them
// are already on the class, and books through the same door the host's «Додати запис» uses (IBookingAdminClient.CreateBookingAsync): the person
// becomes — or is found as — a client of the CLASS's space, so price, payment and membership follow the space's rules. The space's CRM is
// touched only to resolve or create the one client being booked, and nothing of it is returned.
public sealed record LeaderAddStudent(Guid ActorId, string Name, string? AvatarUrl, int ActCount, DateTimeOffset? Since, bool AlreadyBooked);

// RefusalCode: set when the caller may not add at all (and Students is then empty) — the key shows the reason.
public sealed record LeaderAddOptions(string? RefusalCode, string SpaceName = "", int SeatsLeft = 0, IReadOnlyList<LeaderAddStudent>? Students = null, bool PhoneAllowed = true)
{
    public IReadOnlyList<LeaderAddStudent> StudentList => Students ?? [];

    public static LeaderAddOptions Refused(string code) => new(code);
}

// One line per person asked for. ErrorCode is a domain error code (DomainErrorLocalizer) when Added is false.
public sealed record LeaderAddLine(Guid? ActorId, string Name, bool Added, bool AlreadyBooked = false, string? ErrorCode = null);

public sealed record LeaderAddResult(string? RefusalCode, IReadOnlyList<LeaderAddLine> Lines)
{
    public static LeaderAddResult Refused(string code) => new(code, []);

    public int AddedCount => Lines.Count(l => l.Added);
}

public interface ILeaderAddClient
{
    // Why the caller may not add right now, or null when they may. Cheap enough for the dock key to ask on load, so a refusal is a reason, not an absent key.
    Task<string?> GetRefusalAsync(Guid slotId, PlatformActorId caller, CancellationToken cancellationToken);

    Task<LeaderAddOptions> GetOptionsAsync(Guid slotId, PlatformActorId caller, string? search, CancellationToken cancellationToken);

    Task<LeaderAddResult> AddStudentsAsync(Guid slotId, PlatformActorId caller, IReadOnlyCollection<Guid> studentActorIds, CancellationToken cancellationToken);

    Task<LeaderAddResult> AddByPhoneAsync(Guid slotId, PlatformActorId caller, string? name, string? phone, CancellationToken cancellationToken);
}

public sealed class LeaderAddClient : ILeaderAddClient
{
    // The leader's list is read whole and filtered here by name (the people read resolves names for the page it returns).
    private const int StudentWindow = 500;

    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IOwnClassAddClient _ownClass;
    private readonly IBookingAdminClient _bookings;
    private readonly ConductorPhoneAddRateLimiter _rateLimiter;
    private readonly TimeProvider _clock;
    private readonly ILogger<LeaderAddClient> _logger;

    public LeaderAddClient(
        IServiceScopeFactory scopeFactory, IOwnClassAddClient ownClass, IBookingAdminClient bookings, ConductorPhoneAddRateLimiter rateLimiter, TimeProvider clock, ILogger<LeaderAddClient> logger)
    {
        _scopeFactory = scopeFactory;
        _ownClass = ownClass;
        _bookings = bookings;
        _rateLimiter = rateLimiter;
        _clock = clock;
        _logger = logger;
    }

    public async Task<string?> GetRefusalAsync(Guid slotId, PlatformActorId caller, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var own = await CheckAsync(scope.ServiceProvider, slotId, caller, cancellationToken).ConfigureAwait(false);
        return own.OwnRoute ? await _ownClass.GetRefusalAsync(slotId, caller, cancellationToken).ConfigureAwait(false) : own.Refusal;
    }

    public async Task<LeaderAddOptions> GetOptionsAsync(Guid slotId, PlatformActorId caller, string? search, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var check = await CheckAsync(sp, slotId, caller, cancellationToken).ConfigureAwait(false);
        if (check.OwnRoute)
            return await _ownClass.GetOptionsAsync(slotId, caller, search, cancellationToken).ConfigureAwait(false);
        if (check.Refusal is { } refusal)
            return LeaderAddOptions.Refused(refusal);

        var tenant = check.Tenant!.Value;
        var booked = await BookedActorsAsync(sp, tenant, slotId, cancellationToken).ConfigureAwait(false);
        var page = await sp.GetRequiredService<IPeopleClient>()
            .GetTeacherPeopleAsync(caller, new PeopleQuery(PeopleRelationFilter.Clients, PeopleStateFilter.All, 0, StudentWindow), cancellationToken).ConfigureAwait(false);

        var term = search?.Trim();
        var students = page.Rows
            .Where(r => !r.IsHidden && !r.IsBlocked && r.ActorId != caller)
            .Where(r => string.IsNullOrEmpty(term) || r.DisplayName.Contains(term, StringComparison.CurrentCultureIgnoreCase))
            .OrderBy(r => r.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .Select(r => new LeaderAddStudent(r.ActorId.Value, r.DisplayName, r.AvatarUrl, r.ActCount, r.Since, booked.Contains(r.ActorId.Value)))
            .ToList();

        return new LeaderAddOptions(null, await SpaceNameAsync(sp, tenant, cancellationToken).ConfigureAwait(false), check.SeatsLeft, students);
    }

    public async Task<LeaderAddResult> AddStudentsAsync(
        Guid slotId, PlatformActorId caller, IReadOnlyCollection<Guid> studentActorIds, CancellationToken cancellationToken)
    {
        if (studentActorIds.Count == 0)
            return LeaderAddResult.Refused(DomainErrorCodes.LeaderAdd.NothingChosen);

        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var check = await CheckAsync(sp, slotId, caller, cancellationToken).ConfigureAwait(false);
        if (check.OwnRoute)
            return await _ownClass.AddStudentsAsync(slotId, caller, studentActorIds, cancellationToken).ConfigureAwait(false);
        if (check.Refusal is { } refusal)
            return LeaderAddResult.Refused(refusal);

        var tenant = check.Tenant!.Value;
        var own = (await sp.GetRequiredService<IPeopleClient>()
                .GetTeacherPeopleAsync(caller, new PeopleQuery(PeopleRelationFilter.Clients, PeopleStateFilter.All, 0, StudentWindow), cancellationToken).ConfigureAwait(false))
            .Rows.Where(r => !r.IsHidden && !r.IsBlocked && r.ActorId != caller)
            .ToDictionary(r => r.ActorId.Value);
        var booked = await BookedActorsAsync(sp, tenant, slotId, cancellationToken).ConfigureAwait(false);

        var lines = new List<LeaderAddLine>();
        foreach (var id in studentActorIds.Distinct())
        {
            // A person who is not in the caller's own list is refused by name-less line: the server never books someone the leader could not have picked.
            if (!own.TryGetValue(id, out var row))
            {
                lines.Add(new LeaderAddLine(id, string.Empty, false, ErrorCode: DomainErrorCodes.LeaderAdd.StudentNotInList));
                continue;
            }

            if (booked.Contains(id))
            {
                lines.Add(new LeaderAddLine(id, row.DisplayName, false, AlreadyBooked: true, ErrorCode: DomainErrorCodes.Booking.DuplicateActiveBooking));
                continue;
            }

            lines.Add(await BookStudentAsync(sp, tenant, check.Capacity, slotId, new PlatformActorId(id), row.DisplayName, cancellationToken).ConfigureAwait(false));
        }

        return new LeaderAddResult(null, lines);
    }

    public async Task<LeaderAddResult> AddByPhoneAsync(Guid slotId, PlatformActorId caller, string? name, string? phone, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var check = await CheckAsync(sp, slotId, caller, cancellationToken).ConfigureAwait(false);
        // A practitioner's own class has no client base to mint a person into (the studio of a rented hall keeps its own, which is not the renter's): no phone door there.
        if (check.OwnRoute)
            return LeaderAddResult.Refused(DomainErrorCodes.LeaderAdd.NotLeader);
        if (check.Refusal is { } refusal)
            return LeaderAddResult.Refused(refusal);

        if (!TrySplitName(name, out var first, out var last))
            return LeaderAddResult.Refused(DomainErrorCodes.LeaderAdd.NameRequired);
        if (string.IsNullOrWhiteSpace(phone) || !AccountPhoneKey.TryCreate(phone, out var phoneKey))
            return LeaderAddResult.Refused(DomainErrorCodes.LeaderAdd.PhoneInvalid);
        if (!_rateLimiter.TryAcquire(caller, phoneKey))
            return LeaderAddResult.Refused(DomainErrorCodes.LeaderAdd.RateLimited);

        var tenant = check.Tenant!.Value;
        var display = $"{first} {last}".Trim();
        var clients = sp.GetRequiredService<IClientRepository>();
        var found = await clients.FindByPhoneAsync(tenant, phone, cancellationToken).ConfigureAwait(false);
        if (found.Count > 1)
            return LeaderAddResult.Refused(DomainErrorCodes.LeaderAdd.PhoneAmbiguous);

        Guid clientId;
        if (found.Count == 1)
        {
            clientId = found[0].Id.Value;
        }
        else
        {
            try
            {
                clientId = (await sp.GetRequiredService<CreateClientHandler>().HandleAsync(
                    new CreateClientCommand(tenant, first, last, Email: null, phone, GdprConsentGiven: true, LastNameOptional: true, ClientOrigin.ConductorPhone),
                    cancellationToken).ConfigureAwait(false)).Id;
            }
            catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
            {
                return new LeaderAddResult(null, [new LeaderAddLine(null, display, false, ErrorCode: ex.Message)]);
            }
        }

        return new LeaderAddResult(null, [await BookClientAsync(clientId, null, display, tenant, check.Capacity, slotId, cancellationToken).ConfigureAwait(false)]);
    }

    private async Task<LeaderAddLine> BookStudentAsync(
        IServiceProvider sp, TenantId tenant, int capacity, Guid slotId, PlatformActorId person, string name, CancellationToken cancellationToken)
    {
        var linkCommand = await sp.GetRequiredService<ILinkedClientCommandLookup>()
            .ForAsync(tenant, person, ClientOrigin.Booking, cancellationToken).ConfigureAwait(false);
        var clientId = await sp.GetRequiredService<ResolveOrCreateLinkedClientHandler>().HandleAsync(linkCommand, cancellationToken).ConfigureAwait(false);
        return await BookClientAsync(clientId.Value, person.Value, name, tenant, capacity, slotId, cancellationToken).ConfigureAwait(false);
    }

    private async Task<LeaderAddLine> BookClientAsync(
        Guid clientId, Guid? actorId, string name, TenantId tenant, int capacity, Guid slotId, CancellationToken cancellationToken)
    {
        try
        {
            await _bookings.CreateBookingAsync(tenant, clientId, slotId, capacity, cancellationToken).ConfigureAwait(false);
            return new LeaderAddLine(actorId, name, true);
        }
        catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Booking.DuplicateActiveBooking)
        {
            return new LeaderAddLine(actorId, name, false, AlreadyBooked: true, ErrorCode: ex.Message);
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            _logger.LogInformation("Leader add for slot {SlotId} refused: {Code}", slotId, ex.Message);
            return new LeaderAddLine(actorId, name, false, ErrorCode: ex.Message);
        }
    }

    // OwnRoute: a practitioner's own class (with no studio, or in a rented hall) is not this door's — OwnClassAddClient answers it (its own owner check).
    private readonly record struct Check(string? Refusal, TenantId? Tenant = null, int Capacity = 0, int SeatsLeft = 0, bool OwnRoute = false);

    // Who may add: the class's leader — the studio instructor linked to this person — of a class held in a space (not the owner-practitioner's own
    // route, which has its own door), before it starts, not cancelled or draft, with a seat left. Every other caller gets the same answer as a class
    // that does not exist, so it never confirms that the class is there.
    private async Task<Check> CheckAsync(IServiceProvider sp, Guid slotId, PlatformActorId caller, CancellationToken cancellationToken)
    {
        var detail = await sp.GetRequiredService<GetEventDetailHandler>()
            .HandleAsync(new GetEventDetailQuery(new ScheduleSlotId(slotId)), cancellationToken).ConfigureAwait(false);
        // #11698 — and the owner of a class in a rented hall: it is theirs, and that door asks again whether it may answer them (OwnClass.IsOf).
        if (detail is { Owner.Kind: SlotOwnerKind.Practitioner } own && (own.TenantId is null || own.Owner.Id == caller.Value))
            return new Check(null, OwnRoute: true);
        if (detail?.TenantId is not { } tenantGuid || detail.Owner.Kind == SlotOwnerKind.Practitioner)
            return new Check(DomainErrorCodes.LeaderAdd.NotLeader);

        var leads = await sp.GetRequiredService<IsActorSlotInstructorHandler>()
            .HandleAsync(new IsActorSlotInstructorQuery(new ScheduleSlotId(slotId), caller), cancellationToken).ConfigureAwait(false);
        if (!leads)
            return new Check(DomainErrorCodes.LeaderAdd.NotLeader);

        if (detail.Status == "Cancelled")
            return new Check(DomainErrorCodes.LeaderAdd.ClassCancelled);
        if (detail.Status == "Draft")
            return new Check(DomainErrorCodes.LeaderAdd.NotLeader);
        if (_clock.GetUtcNow() >= detail.StartUtc)
            return new Check(DomainErrorCodes.LeaderAdd.ClassStarted);

        var tenant = new TenantId(tenantGuid);
        var availability = await _bookings.GetSlotAvailabilityAsync(tenant, slotId, cancellationToken).ConfigureAwait(false);
        var seatsLeft = Math.Max(0, (availability?.Capacity ?? detail.Capacity) - (availability?.BookedCount ?? 0));
        return seatsLeft == 0
            ? new Check(DomainErrorCodes.Booking.ClassIsFull, tenant, detail.Capacity)
            : new Check(null, tenant, detail.Capacity, seatsLeft);
    }

    // The platform people already booked on the class: a client booking counts through the client's linked account, an actor-subject booking directly.
    private async Task<HashSet<Guid>> BookedActorsAsync(IServiceProvider sp, TenantId tenant, Guid slotId, CancellationToken cancellationToken)
    {
        var bookings = await _bookings.GetSlotBookingsAsync(tenant, slotId, cancellationToken).ConfigureAwait(false);
        var actors = new HashSet<Guid>(bookings.Where(b => b.SubjectKind == BookingSubjectKind.PlatformActor).Select(b => b.SubjectId));
        var clientIds = bookings.Where(b => b.SubjectKind == BookingSubjectKind.Client).Select(b => new CrmClientId(b.SubjectId)).ToList();
        if (clientIds.Count > 0)
        {
            foreach (var client in await sp.GetRequiredService<IClientRepository>().GetByIdsAsync(tenant, clientIds, cancellationToken).ConfigureAwait(false))
            {
                if (client.LinkedActorId is { } actor)
                    actors.Add(actor.Value);
            }
        }

        return actors;
    }

    private static async Task<string> SpaceNameAsync(IServiceProvider sp, TenantId tenant, CancellationToken cancellationToken)
        => (await sp.GetRequiredService<ITenantRepository>().FindAsync(tenant, cancellationToken).ConfigureAwait(false))?.Name ?? string.Empty;

    // «Марта» is enough: the first word is the name, the rest — if any — the surname.
    private static bool TrySplitName(string? raw, out string first, out string last)
    {
        first = last = string.Empty;
        var parts = (raw ?? string.Empty).Split((char[]?)null, 2, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        if (parts.Length == 0)
            return false;
        first = parts[0];
        last = parts.Length > 1 ? parts[1] : string.Empty;
        return true;
    }
}
