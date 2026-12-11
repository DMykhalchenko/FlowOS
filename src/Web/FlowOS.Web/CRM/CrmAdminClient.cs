// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Pagination;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Queries;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Profile;
using FlowOS.Modules.Telegram.Application.Queries;
using FlowOS.Web.Scheduling;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using BookingClientId = FlowOS.Modules.Booking.Domain.ValueObjects.ClientId;
using FlowOS.Web.People;

namespace FlowOS.Web.CRM;

public interface ICrmAdminClient
{
    Task<PagedResult<ClientDto>> SearchClientsAsync(TenantId tenantId, string? searchTerm, int page, int pageSize, CancellationToken cancellationToken);
    // #2540 — the read behind the «Клієнти» feed cell: who JOINED in this window. Distinct from
    // SearchClientsAsync, which answers "does this name exist" and requires you to already know it.
    Task<IReadOnlyList<ClientDto>> GetJoinedInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken);

    Task<ClientDto?> GetClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken);
    Task<ClientCardModel?> GetClientCardAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken);
    // #6245 — email is optional here (unlike the full Create-client admin page), so a picker's inline
    // create can honour #6123's name-only minimal-contact rule without forcing an email prompt mid-pick.
    Task<ClientDto> CreateClientAsync(TenantId tenantId, string firstName, string lastName, string? email, string? phone, CancellationToken cancellationToken);
    // #9445 — «Додати учня»: the surname is optional there (the board's «Прізвище · необовʼязково»), and a phone OR an e-mail is enough.
    // A default member, so the many test doubles of this interface need no change; CrmAdminClient overrides it with the real create.
    Task<ClientDto> AddStudentAsync(TenantId tenantId, string firstName, string? lastName, string? email, string? phone, CancellationToken cancellationToken)
        => CreateClientAsync(tenantId, firstName, lastName ?? string.Empty, email, phone, cancellationToken);

    // Google v2 G1 (#10255) — the student import: one reader for a pasted table, a CSV and a Google Contacts CSV, and the confirm that creates each accepted row (or merges it into the student the space has).
    // Default members, like AddStudentAsync, so the test doubles of this interface need no change.
    Task<FlowOS.Modules.CRM.Application.Commands.ClientImportResult> ParseClientImportAsync(TenantId tenantId, string rawInput, CancellationToken cancellationToken)
        => throw new NotSupportedException();

    Task<IReadOnlyList<FlowOS.Modules.CRM.Application.Commands.ClientImportConfirmRowResult>> ConfirmClientImportAsync(
        TenantId tenantId, IReadOnlyList<FlowOS.Modules.CRM.Application.Commands.ClientImportConfirmRow> rows, CancellationToken cancellationToken)
        => throw new NotSupportedException();
    // #6365 — a visitor who gives no personal data at all, not even a name. `displayLabel` is an
    // optional, non-identifying roster tag (e.g. "Гість 1"); unlike CreateClientAsync above, no
    // first/last name is collected or required.
    Task<ClientDto> CreateAnonymousVisitorAsync(TenantId tenantId, string? displayLabel, CancellationToken cancellationToken);
    Task<ClientDto> UpdateClientAsync(TenantId tenantId, Guid clientId, string firstName, string lastName, string email, string? phone, CancellationToken cancellationToken);
    Task<ClientDto> InactivateClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken);
    Task<ClientDto> ReactivateClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken);
    Task<ClientDto> SetClientNoteAsync(TenantId tenantId, Guid clientId, string? note, CancellationToken cancellationToken);
    // #7486 layer 9 (D52-X15) — the cards the host may fold this one into, and the fold itself. Who may (owner / administrator) is the
    // caller's check (IClientNoteAccess), asked again at the moment of the merge; the moves onto the survivor follow ClientsMerged.
    Task<MergeCandidates> GetMergeCandidatesAsync(TenantId tenantId, Guid startedFrom, string? searchTerm, CancellationToken cancellationToken);
    Task<ClientDto> MergeClientsAsync(TenantId tenantId, Guid survivorId, Guid retiredId, CancellationToken cancellationToken);

    // #2168 — issues (or re-returns) the invitation token for a client with no account. The Web layer turns
    // it into a link; the domain refuses an erased, blocked, or already-linked client.
    Task<string> InviteClientAsStudentAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken);

    // #2659 — the studio-local client a platform actor IS, if any. Notification delivery is keyed to this
    // (`client:<id>`), not to the actor, so a preference written against the actor could never be found.
    Task<ClientDto?> GetClientByActorAsync(TenantId tenantId, Guid actorId, CancellationToken cancellationToken);

    // #2659 — every studio this person is a client of, with the client id each studio knows them by. A student
    // holds no tenant claim, so this is the only way to find the studios whose notifications concern them.
    // #3868 — carries the studio's own name, not just its id: a delivery row naming "this studio" needs
    // something to name it WITH.
    Task<IReadOnlyList<(TenantId TenantId, Guid ClientId, string TenantName)>> GetStudiosWhereActorIsClientAsync(Guid actorId, CancellationToken cancellationToken);
}

// SCOPE-ISOLATED (ADR-0014, #2454) — and this one was not a precaution, it was a live defect.
//
// This client used to constructor-inject its handlers, which binds them to the CIRCUIT's DbContext: in Blazor
// Server one DI scope IS the circuit, so every feed cell on screen shared one CrmDbContext. Two cells loading
// at once raced on it, EF threw "a second operation was started on this context instance", and the feed's own
// SafeLoadAsync caught it and DEGRADED THE CELL TO EMPTY.
//
// The visible result, on a live studio with seven clients in the table: «Клієнти» said "Nobody joined in this
// period." Not an error, not a retry — a calm, wrong, believable answer. The roster was gone from the
// application and the only trace was one line in a server log nobody was reading. Found by opening the cell
// (#2168's own verification needed the card behind it), never by a test, and never by a screenshot — a
// screenshot of an empty roster looks exactly like a studio with no clients.
//
// So: one fresh DI child scope per operation. Overlapping calls now own their own DbContext and cannot race.
public sealed class CrmAdminClient : ICrmAdminClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public CrmAdminClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<PagedResult<ClientDto>> SearchClientsAsync(
        TenantId tenantId, string? searchTerm, int page, int pageSize, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var search = scope.ServiceProvider.GetRequiredService<SearchClientsQueryHandler>();

        return await search
            .HandleAsync(new SearchClientsQuery(tenantId, searchTerm, PageRequest.Of(page, pageSize)), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<ClientDto>> GetJoinedInWindowAsync(
        TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var joined = scope.ServiceProvider.GetRequiredService<GetTenantClientsInWindowQueryHandler>();

        return await joined
            .HandleAsync(new GetTenantClientsInWindowQuery(tenantId, from, to), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<ClientDto?> GetClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var get = scope.ServiceProvider.GetRequiredService<GetClientQueryHandler>();

        return await get
            .HandleAsync(new GetClientQuery(tenantId, new ClientId(clientId)), cancellationToken)
            .ConfigureAwait(false);
    }

    // The card's four reads run inside ONE scope, sequentially — they are one logical read, and a single
    // scope is what keeps them off the circuit's context, not what makes them concurrent.
    public async Task<ClientCardModel?> GetClientCardAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        var client = await sp.GetRequiredService<GetClientQueryHandler>()
            .HandleAsync(new GetClientQuery(tenantId, new ClientId(clientId)), cancellationToken)
            .ConfigureAwait(false);

        if (client is null) return null;

        // #3802 — ask the module which memberships this client can draw on, and in which order. What this
        // replaced took a page of 10, filtered on the raw Status STRING, and sorted OrderByDescending —
        // three defects at once: it showed the LATEST-expiring membership while consumption draws the
        // SOONEST-expiring, it hid every membership after the first, and "Active" is not the same question
        // as usable-today (a membership can read Active and be outside its window or exhausted).
        //
        // The order here is the module's, so the head of the list is the membership a booking would
        // actually draw — the operator and the booking path can no longer name different ones.
        var usableMemberships = await sp.GetRequiredService<GetUsableMembershipsQueryHandler>()
            .HandleAsync(
                new GetUsableMembershipsQuery(
                    tenantId,
                    new MembershipClientId(clientId),
                    DateOnly.FromDateTime(sp.GetRequiredService<StudioTime>().Today),
                    PlanScope.None),
                cancellationToken)
            .ConfigureAwait(false);

        var counts = await sp.GetRequiredService<GetClientBookingCountsQueryHandler>()
            .HandleAsync(new GetClientBookingCountsQuery(tenantId, new BookingClientId(clientId)), cancellationToken)
            .ConfigureAwait(false);

        var recentPage = await sp.GetRequiredService<GetClientBookingsQueryHandler>()
            .HandleAsync(
                new GetClientBookingsQuery(tenantId, new BookingClientId(clientId), PageRequest.Of(1, 5)),
                cancellationToken)
            .ConfigureAwait(false);

        DateTimeOffset? lastSeen = recentPage.Items.Count > 0
            ? recentPage.Items.Max(b => b.ConfirmedAtUtc ?? b.RequestedAtUtc)
            : null;

        // #4789 — verified/connected contact channels. Only resolvable when the client has an account
        // (LinkedActorId) — an unlinked (walk-in/staff-entered) client has no FlowOSUser to check, so all
        // three flags stay their default (false/null). Deliberately NOT ITelegramConnectClient.GetAsync,
        // which mints a fresh one-time invite code as a side effect whenever the actor isn't connected —
        // a card view must never issue Telegram invite codes just by being opened.
        var isEmailConfirmed = false;
        bool? isPhoneVerified = null;
        var isTelegramConnected = false;
        string? avatarRef = null;
        var phone = client.Phone;
        if (client.LinkedActorId is { } actorGuid)
        {
            var users = sp.GetRequiredService<UserManager<FlowOSUser>>();
            var user = await users.FindByIdAsync(actorGuid.ToString()).ConfigureAwait(false);
            if (user is not null)
            {
                isEmailConfirmed = user.EmailConfirmed;
                isPhoneVerified = string.IsNullOrWhiteSpace(user.PhoneNumber) ? null : user.PhoneNumberConfirmed;

                // #5608 — retroactive half of #5503: Client.Link only backfills Phone at the moment it is
                // called, so a client linked before that fix shipped (or confirmed only afterwards) is
                // still phone-less here. Re-run the same idempotent backfill lazily on card read, reusing
                // Client.Link's own guard (fills a blank Phone only, never overwrites a studio-typed one).
                if (string.IsNullOrWhiteSpace(client.Phone) && user.PhoneNumberConfirmed && !string.IsNullOrWhiteSpace(user.PhoneNumber))
                {
                    // #5733 — canonicalize through AccountPhoneKey before writing it onto the CRM Client.
                    // Identity's PhoneNumber column is the account's own field to write, not something CRM
                    // controls, and it is not always the canonical spelling AccountPhoneKey defines (a
                    // leading '+' can be missing on a row a write path assigned without going through the
                    // key type). CRM's own PhoneNumber.NormalizePhone only PRESERVES a leading '+' that is
                    // already there — it does not add one — so it cannot fix this on the way in; the account
                    // phone must already be in E.164 form before it reaches the CRM aggregate.
                    var canonicalPhone = AccountPhoneKey.TryCreate(user.PhoneNumber, out var accountPhoneKey)
                        ? accountPhoneKey.Value
                        : user.PhoneNumber;

                    // The number is already known-correct from the account we just read, independent of
                    // whether the backfill write below succeeds — so a transient persist failure (a
                    // concurrency conflict, a race with another mutation on the same client) degrades to
                    // "not saved yet, try again next card open" rather than failing this whole read, which
                    // was an always-succeeding blank-phone read before this change existed.
                    try
                    {
                        await sp.GetRequiredService<BackfillClientPhoneHandler>()
                            .HandleAsync(
                                new BackfillClientPhoneCommand(tenantId, new ClientId(clientId), new PlatformActorId(actorGuid), canonicalPhone),
                                cancellationToken)
                            .ConfigureAwait(false);
                    }
                    // Two distinct failure shapes here: Client.Link itself throws InvalidOperationException
                    // for a domain guard (erased client, linked to a different actor — neither should be
                    // reachable given we already resolved this client by its own LinkedActorId, but the
                    // guard is the contract, not an assumption); SaveChangesAsync throws DbUpdateException
                    // (or DbUpdateConcurrencyException, a subtype) for the persist-layer race the comment
                    // above actually describes. Both degrade the same way — QA (PR #5672 review).
                    catch (Exception ex) when (ex is InvalidOperationException or DbUpdateException)
                    {
                        sp.GetRequiredService<ILogger<CrmAdminClient>>()
                            .LogWarning(ex, "CRM phone backfill failed for client {ClientId}; card still shows the account phone this time", clientId);
                    }

                    phone = canonicalPhone;
                    isPhoneVerified = true;
                }
            }

            var telegramBindings = sp.GetRequiredService<ITelegramIdentityBindingRepository>();
            var binding = await telegramBindings
                .FindActiveByActorIdAsync(tenantId, new PlatformActorId(actorGuid), cancellationToken)
                .ConfigureAwait(false);
            isTelegramConnected = binding is not null;

            // #6738 — the client's face, when they have an account and a photo. Decorative: a failed read leaves the
            // letter circle rather than failing the whole card. An erased client keeps no face.
            if (!client.IsErased)
            {
                try
                {
                    avatarRef = await sp.GetRequiredService<IPersonAvatarClient>()
                        .GetAsync(new PlatformActorId(actorGuid), cancellationToken)
                        .ConfigureAwait(false);
                }
                catch (Exception ex) when (ex is not OperationCanceledException)
                {
                    sp.GetRequiredService<ILogger<CrmAdminClient>>()
                        .LogWarning(ex, "CRM client card: avatar lookup failed for client {ClientId}; showing the letter circle", clientId);
                }
            }
        }

        return new ClientCardModel(
            client.Id,
            client.FirstName,
            client.LastName,
            client.Email,
            phone,
            client.Status,
            client.IsErased,
            client.LinkedActorId is not null,
            isEmailConfirmed,
            isPhoneVerified,
            isTelegramConnected,
            client.PrivateNote,
            counts.Total,
            counts.Confirmed,
            lastSeen,
            usableMemberships,
            recentPage.Items,
            avatarRef,
            client.IsPhoneUnconfirmed);
    }

    public async Task<ClientDto> CreateClientAsync(
        TenantId tenantId, string firstName, string lastName, string? email, string? phone, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var create = scope.ServiceProvider.GetRequiredService<CreateClientHandler>();

        return await create
            .HandleAsync(new CreateClientCommand(tenantId, firstName, lastName, email, phone, GdprConsentGiven: true), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<FlowOS.Modules.CRM.Application.Commands.ClientImportResult> ParseClientImportAsync(TenantId tenantId, string rawInput, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.CRM.Application.Commands.ParseClientImportHandler>();
        return await handler.HandleAsync(new FlowOS.Modules.CRM.Application.Commands.ParseClientImportCommand(tenantId, rawInput), cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<FlowOS.Modules.CRM.Application.Commands.ClientImportConfirmRowResult>> ConfirmClientImportAsync(
        TenantId tenantId, IReadOnlyList<FlowOS.Modules.CRM.Application.Commands.ClientImportConfirmRow> rows, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var handler = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.CRM.Application.Commands.ConfirmClientImportHandler>();
        return await handler.HandleAsync(new FlowOS.Modules.CRM.Application.Commands.ConfirmClientImportCommand(tenantId, rows), cancellationToken).ConfigureAwait(false);
    }

    public async Task<ClientDto> AddStudentAsync(
        TenantId tenantId, string firstName, string? lastName, string? email, string? phone, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var create = scope.ServiceProvider.GetRequiredService<CreateClientHandler>();

        return await create
            .HandleAsync(new CreateClientCommand(tenantId, firstName, lastName ?? string.Empty, email, phone, GdprConsentGiven: true, LastNameOptional: true), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<ClientDto> CreateAnonymousVisitorAsync(TenantId tenantId, string? displayLabel, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var create = scope.ServiceProvider.GetRequiredService<CreateAnonymousVisitorHandler>();

        return await create
            .HandleAsync(new CreateAnonymousVisitorCommand(tenantId, displayLabel), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<ClientDto> UpdateClientAsync(
        TenantId tenantId, Guid clientId, string firstName, string lastName, string email, string? phone, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var update = scope.ServiceProvider.GetRequiredService<UpdateClientProfileHandler>();

        return await update
            .HandleAsync(new UpdateClientProfileCommand(tenantId, new ClientId(clientId), firstName, lastName, email, phone), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<ClientDto> InactivateClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var inactivate = scope.ServiceProvider.GetRequiredService<InactivateClientHandler>();

        return await inactivate
            .HandleAsync(new InactivateClientCommand(tenantId, new ClientId(clientId)), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<ClientDto> ReactivateClientAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var reactivate = scope.ServiceProvider.GetRequiredService<ReactivateClientHandler>();

        return await reactivate
            .HandleAsync(new ReactivateClientCommand(tenantId, new ClientId(clientId)), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<string> InviteClientAsStudentAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var invite = scope.ServiceProvider.GetRequiredService<InviteClientAsStudentHandler>();

        var token = await invite
            .HandleAsync(new InviteClientAsStudentCommand(tenantId, new ClientId(clientId)), cancellationToken)
            .ConfigureAwait(false);

        return token.Value;
    }

    public async Task<ClientDto?> GetClientByActorAsync(TenantId tenantId, Guid actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var clients = scope.ServiceProvider.GetRequiredService<IClientRepository>();

        var client = await clients
            .FindByLinkedActorAsync(tenantId, new FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId(actorId), cancellationToken)
            .ConfigureAwait(false);

        return client is null ? null : ClientDto.From(client);
    }

    public async Task<IReadOnlyList<(TenantId TenantId, Guid ClientId, string TenantName)>> GetStudiosWhereActorIsClientAsync(Guid actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var clients = scope.ServiceProvider.GetRequiredService<IClientRepository>();
        var tenants = scope.ServiceProvider.GetRequiredService<FlowOS.Modules.Platform.Application.Tenants.ITenantRepository>();

        var rows = await clients
            .GetByLinkedActorAcrossTenantsAsync(new FlowOS.BuildingBlocks.Domain.Platform.PlatformActorId(actorId), cancellationToken)
            .ConfigureAwait(false);

        var result = new List<(TenantId, Guid, string)>(rows.Count);
        foreach (var c in rows)
        {
            var tenant = await tenants.FindAsync(c.TenantId, cancellationToken).ConfigureAwait(false);
            result.Add((c.TenantId, c.Id.Value, tenant?.Name ?? string.Empty));
        }

        // #11449 — by the space's name, then the ids: the repository returns them in no order, and the first row decides whose
        // notification preferences the settings body loads. A space with no name last.
        return [.. result.ByName(r => r.Item3, r => r.Item1.Value, r => r.Item2)];
    }

    public async Task<MergeCandidates> GetMergeCandidatesAsync(TenantId tenantId, Guid startedFrom, string? searchTerm, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var candidates = scope.ServiceProvider.GetRequiredService<GetMergeCandidatesQueryHandler>();

        return await candidates
            .HandleAsync(new GetMergeCandidatesQuery(tenantId, new ClientId(startedFrom), searchTerm), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<ClientDto> MergeClientsAsync(TenantId tenantId, Guid survivorId, Guid retiredId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var merge = scope.ServiceProvider.GetRequiredService<MergeClientsHandler>();

        return await merge
            .HandleAsync(new MergeClientsCommand(tenantId, new ClientId(survivorId), new ClientId(retiredId)), cancellationToken)
            .ConfigureAwait(false);
    }

    public async Task<ClientDto> SetClientNoteAsync(TenantId tenantId, Guid clientId, string? note, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var setNote = scope.ServiceProvider.GetRequiredService<SetClientNoteHandler>();

        return await setNote
            .HandleAsync(new SetClientNoteCommand(tenantId, new ClientId(clientId), note), cancellationToken)
            .ConfigureAwait(false);
    }
}
