// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Online;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Tenants;
using FlowOS.Modules.Scheduling.Application.Commands;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Modules.Scheduling.Domain.ValueObjects;
using FlowOS.Web.Practitioner;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Scheduling;

// A studio a teacher may send a request to host her class: its name for the «за запитом» row of the organiser sheet, and its id for the request.
public sealed record RequestableStudio(Guid TenantId, string Name, string? LogoRef);

// What the wizard holds of a class the teacher asks a studio to host. The studio is named by the call; the hall is the studio's to assign when it confirms, so none is carried.
public sealed record HostingRequestDraft(
    string Title, DateTimeOffset StartUtc, DateTimeOffset EndUtc, int Seats, string? Discipline, long? PriceKopecks, string? Description,
    ClassFormat Format, string? MeetingLink, PaymentTerms? Terms);

// A request as the studio sees it on its sheet (board HostingRequest). The requester is named here, composed from her profile — Scheduling holds only her actor id.
public sealed record HostingRequestForStudio(
    Guid RequestId, SlotHostingStatus Status, string Title, DateTimeOffset StartUtc, DateTimeOffset EndUtc, int Seats, string Discipline, long? PriceKopecks, ClassFormat Format,
    string? RequesterName, IReadOnlyList<HostingRequestHallOption> Halls);

// A «Чернетка» of a request as its author reopens it (#8266 c). Start, end and seats are null for a draft saved before they were given; the studio is the one the draft names.
public sealed record HostingRequestDraftDetail(
    Guid DraftId, Guid StudioTenantId, string StudioName, string Title, DateTimeOffset? StartUtc, DateTimeOffset? EndUtc, int? Seats, string? Discipline, long? PriceKopecks, string? Description,
    ClassFormat Format, string? MeetingLink, PaymentTerms Terms);

public interface IHostingRequestClient
{
    // #7431 S6d — the studio's side. Every call asks first whether the person owns or administers THAT studio (the account's own answer, never a claim): anyone else reads «not found».
    Task<HostingRequestForStudio?> GetForStudioAsync(PlatformActorId actorId, Guid studioTenantId, Guid requestId, CancellationToken cancellationToken);

    // «Підтвердити»: mints the class in the hall the studio assigns (null = the studio's default space, an online class takes none). Domain refusals arrive as InvalidOperationException codes.
    Task ConfirmAsync(PlatformActorId actorId, Guid studioTenantId, Guid requestId, Guid? hallId, CancellationToken cancellationToken);

    Task DeclineAsync(PlatformActorId actorId, Guid studioTenantId, Guid requestId, CancellationToken cancellationToken);

    // #7431 S6b — «Чернетка» of a request: the teacher's own draft naming the studio asked (DEC-373). Nobody but her can see it until it is sent.
    Task<Guid> SaveRequestDraftAsync(PlatformActorId actorId, Guid studioTenantId, HostingRequestDraft draft, CancellationToken cancellationToken);

    // «Надіслати студії»: the draft becomes the request the studio sees, in one unit of work. If the send refuses, the draft this call made is removed so a retry starts clean.
    Task SendRequestAsync(PlatformActorId actorId, Guid studioTenantId, HostingRequestDraft draft, CancellationToken cancellationToken);

    // #7431 S6a — the studios this person may ask: an ACTIVE collaboration AND a roster entry linked to her in that studio (DEC-254). Eligibility is the CALLER's duty — the send command
    // does not check it — so the wizard asks here before it offers a studio. A caller that is the studio's own host must not offer its own studio as a request; this read does not know the caller's tenant and does not filter it.
    Task<IReadOnlyList<RequestableStudio>> GetRequestableStudiosAsync(PlatformActorId actorId, CancellationToken cancellationToken);

    // #8266 c — the teacher's own draft, to reopen it in the wizard. Null for a draft that is missing, not hers, or already sent: one answer for every case.
    Task<HostingRequestDraftDetail?> GetRequestDraftAsync(PlatformActorId actorId, Guid draftId, CancellationToken cancellationToken);

    // #8266 c — «Чернетка» on a draft she already has: the content is replaced in place, so a second save is not a second draft. The studio is the draft's own and cannot be changed here.
    Task ReviseRequestDraftAsync(PlatformActorId actorId, Guid draftId, HostingRequestDraft draft, CancellationToken cancellationToken);

    // #8266 c — «Надіслати студії» on a draft she already has: the current content is saved into it, then it is sent. Unlike SendRequestAsync a refused send does NOT remove the draft — it is
    // hers, not one this call made, and a studio that ended the collaboration must not cost her what she wrote. The revision is saved before the send, so when the send is refused (an
    // incomplete draft, the studio no longer askable after the check) the draft keeps what is on her screen, not what she opened it with.
    Task SendExistingRequestDraftAsync(PlatformActorId actorId, Guid draftId, HostingRequestDraft draft, CancellationToken cancellationToken);

    // #8266 — what «Календар» draws for the author (board MyRequestsCalendar): her pending requests and her drafts, each with the studio's name. Only her own: the reader keys on the actor alone.
    Task<IReadOnlyList<MyRequestRow>> GetMyRequestsAsync(PlatformActorId actorId, CancellationToken cancellationToken);

    // #8518 — the author withdraws her own PENDING request (board HostingRequestAuthor, «Скасувати запит»). The acting actor is the session's, never a field: the handler refuses a request that is not hers
    // (slot_hosting.not_the_requester) and one that is no longer pending (a domain refusal arrives as InvalidOperationException with its code).
    Task CancelMyRequestAsync(PlatformActorId actorId, Guid studioTenantId, Guid requestId, CancellationToken cancellationToken);
}

// Resolves its collaborators from a fresh DI child scope per call, so overlapping reads of a page and its children never share the circuit's DbContext (ADR-0014, #2453).
public sealed class HostingRequestClient : IHostingRequestClient
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly ILogger<HostingRequestClient> _logger;

    public HostingRequestClient(IServiceScopeFactory scopeFactory, ILogger<HostingRequestClient> logger)
    {
        _scopeFactory = scopeFactory;
        _logger = logger;
    }

    public async Task<IReadOnlyList<RequestableStudio>> GetRequestableStudiosAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await ReadRequestableAsync(scope, actorId, cancellationToken).ConfigureAwait(false);
    }

    private async Task<IReadOnlyList<RequestableStudio>> ReadRequestableAsync(AsyncServiceScope scope, PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var collaborations = await scope.ServiceProvider.GetRequiredService<ICollaborationClient>()
            .GetActiveCollaborationsAsync(actorId, cancellationToken).ConfigureAwait(false);
        if (collaborations.Count == 0)
            return [];

        var linked = await scope.ServiceProvider.GetRequiredService<IStudioInstructorRepository>()
            .GetByLinkedActorIdsAsync([actorId], cancellationToken).ConfigureAwait(false);
        var studiosWithARosterEntry = linked.Select(i => i.TenantId.Value).ToHashSet();

        var eligible = collaborations
            .Where(c => studiosWithARosterEntry.Contains(c.TenantId))
            .GroupBy(c => c.TenantId)
            .Select(g => g.First())
            .ToList();

        // A row with no name cannot be offered; say so, or an eligible studio missing from the sheet leaves no trace to find.
        foreach (var unnamed in eligible.Where(c => string.IsNullOrWhiteSpace(c.TenantName)))
            _logger.LogWarning("Studio {TenantId} is eligible for a hosting request from {ActorId} but has no name; it is not offered.", unnamed.TenantId, actorId.Value);

        return [.. eligible
            .Where(c => !string.IsNullOrWhiteSpace(c.TenantName))
            .Select(c => new RequestableStudio(c.TenantId, c.TenantName!, c.TenantLogoRef))
            .OrderBy(s => s.Name, StringComparer.CurrentCultureIgnoreCase)];
    }

    public async Task<IReadOnlyList<MyRequestRow>> GetMyRequestsAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var mine = await scope.ServiceProvider.GetRequiredService<GetMyHostingRequestsHandler>()
            .HandleAsync(new GetMyHostingRequestsQuery(actorId), cancellationToken).ConfigureAwait(false);

        var tenants = scope.ServiceProvider.GetRequiredService<ITenantRepository>();
        var names = new Dictionary<TenantId, string>();
        foreach (var studio in mine.Pending.Select(r => r.StudioTenantId).Concat(mine.DatedDrafts.Select(d => d.StudioTenantId)).Concat(mine.UndatedDrafts.Select(d => d.StudioTenantId)).Distinct())
        {
            var tenant = await tenants.FindAsync(studio, cancellationToken).ConfigureAwait(false);
            if (tenant is null)
            {
                _logger.LogWarning("Studio {TenantId} named by a hosting request of {ActorId} was not found; the row is not drawn.", studio.Value, actorId.Value);
                continue;
            }

            names[studio] = tenant.Name;
        }

        // The reader's order is kept: pending by start, dated drafts by start, undated by when they were saved, newest first.
        return
        [
            .. mine.Pending.Where(r => names.ContainsKey(r.StudioTenantId))
                .Select(r => new MyRequestRow(r.Id.Value, MyRequestKind.Pending, r.Title, names[r.StudioTenantId], r.StartUtc, r.RequestedAt, r.StudioTenantId.Value, r.EndUtc, r.Seats, r.PriceKopecks, r.Format)),
            .. mine.DatedDrafts.Concat(mine.UndatedDrafts).Where(d => names.ContainsKey(d.StudioTenantId))
                .Select(d => new MyRequestRow(d.Id.Value, MyRequestKind.Draft, d.Title, names[d.StudioTenantId], d.StartUtc, d.UpdatedAt, d.StudioTenantId.Value, d.EndUtc)),
        ];
    }

    public async Task CancelMyRequestAsync(PlatformActorId actorId, Guid studioTenantId, Guid requestId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<CancelSlotHostingRequestHandler>().HandleAsync(
            new CancelSlotHostingRequestCommand(new TenantId(studioTenantId), new SlotHostingRequestId(requestId), HostingParty.Teacher, actorId), cancellationToken).ConfigureAwait(false);
    }

    public async Task<HostingRequestForStudio?> GetForStudioAsync(PlatformActorId actorId, Guid studioTenantId, Guid requestId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        if (!await MayAnswerAsync(scope, actorId, studioTenantId, cancellationToken).ConfigureAwait(false))
            return null;

        var dto = await scope.ServiceProvider.GetRequiredService<GetHostingRequestForStudioHandler>()
            .HandleAsync(new GetHostingRequestForStudioQuery(new TenantId(studioTenantId), new SlotHostingRequestId(requestId)), cancellationToken).ConfigureAwait(false);
        if (dto is null)
            return null;

        string? requesterName = null;
        try
        {
            requesterName = (await scope.ServiceProvider.GetRequiredService<IPractitionerClient>()
                .GetOwnProfileAsync(dto.RequesterActorId, cancellationToken).ConfigureAwait(false))?.DisplayName;
        }
        catch (Exception ex)
        {
            // The name is a courtesy; the request is answerable without it.
            _logger.LogWarning(ex, "Reading the requester's name for hosting request {RequestId} failed", requestId);
        }

        return new HostingRequestForStudio(
            dto.Id.Value, dto.Status, dto.Title, dto.StartUtc, dto.EndUtc, dto.Seats, dto.Discipline, dto.PriceKopecks, dto.Format, requesterName, dto.Halls);
    }

    public async Task ConfirmAsync(PlatformActorId actorId, Guid studioTenantId, Guid requestId, Guid? hallId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        if (!await MayAnswerAsync(scope, actorId, studioTenantId, cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException(DomainErrorCodes.SlotHosting.NotFound);

        await scope.ServiceProvider.GetRequiredService<ConfirmSlotHostingRequestHandler>().HandleAsync(
            new ConfirmSlotHostingRequestCommand(new TenantId(studioTenantId), new SlotHostingRequestId(requestId), hallId is { } h ? new HallId(h) : null),
            cancellationToken).ConfigureAwait(false);
    }

    public async Task DeclineAsync(PlatformActorId actorId, Guid studioTenantId, Guid requestId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        if (!await MayAnswerAsync(scope, actorId, studioTenantId, cancellationToken).ConfigureAwait(false))
            throw new InvalidOperationException(DomainErrorCodes.SlotHosting.NotFound);

        await scope.ServiceProvider.GetRequiredService<DeclineSlotHostingRequestHandler>().HandleAsync(
            new DeclineSlotHostingRequestCommand(new TenantId(studioTenantId), new SlotHostingRequestId(requestId)), cancellationToken).ConfigureAwait(false);
    }

    private static Task<bool> MayAnswerAsync(AsyncServiceScope scope, PlatformActorId actorId, Guid studioTenantId, CancellationToken cancellationToken) =>
        scope.ServiceProvider.GetRequiredService<ISpaceAuthority>().IsOwnerOrAdminAsync(actorId, new TenantId(studioTenantId), cancellationToken);

    public async Task<Guid> SaveRequestDraftAsync(PlatformActorId actorId, Guid studioTenantId, HostingRequestDraft draft, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await CreateDraftAsync(scope, actorId, studioTenantId, draft, cancellationToken).ConfigureAwait(false);
    }

    public async Task SendRequestAsync(PlatformActorId actorId, Guid studioTenantId, HostingRequestDraft draft, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();

        // The list was read when the wizard opened; the studio may have ended the collaboration while she filled five steps. The send command leaves eligibility to its caller,
        // so it is asked again here, in the same scope and before anything is made (review of #8232).
        var askable = await ReadRequestableAsync(scope, actorId, cancellationToken).ConfigureAwait(false);
        if (askable.All(s => s.TenantId != studioTenantId))
            throw new InvalidOperationException(DomainErrorCodes.SlotHosting.StudioNotAskable);

        var draftId = await CreateDraftAsync(scope, actorId, studioTenantId, draft, cancellationToken).ConfigureAwait(false);
        try
        {
            await scope.ServiceProvider.GetRequiredService<SendSlotHostingRequestFromDraftHandler>()
                .HandleAsync(new SendSlotHostingRequestFromDraftCommand(new ScheduleSlotId(draftId), actorId), cancellationToken).ConfigureAwait(false);
        }
        catch
        {
            // A failed clean-up must not replace the error that made it necessary: log it, keep the original.
            try
            {
                await scope.ServiceProvider.GetRequiredService<DiscardOwnDraftHandler>()
                    .HandleAsync(new DiscardOwnDraftCommand(new ScheduleSlotId(draftId), actorId), CancellationToken.None).ConfigureAwait(false);
            }
            catch (Exception discardFailure)
            {
                _logger.LogWarning(discardFailure, "Removing the draft of a request that failed to send failed ({DraftId})", draftId);
            }

            throw;
        }
    }

    public async Task<HostingRequestDraftDetail?> GetRequestDraftAsync(PlatformActorId actorId, Guid draftId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var dto = await scope.ServiceProvider.GetRequiredService<GetOwnHostingRequestDraftHandler>()
            .HandleAsync(new GetOwnHostingRequestDraftQuery(new ScheduleSlotId(draftId), actorId), cancellationToken).ConfigureAwait(false);

        if (dto is null)
            return null;

        // The name of the studio the draft asks, for the review's «Організатор» row. A studio that cannot be found cannot be shown or asked: the draft reads as missing, as a row of
        // «Календар» does (GetMyRequestsAsync).
        var studio = await scope.ServiceProvider.GetRequiredService<ITenantRepository>().FindAsync(dto.StudioTenantId, cancellationToken).ConfigureAwait(false);
        if (studio is null)
        {
            _logger.LogWarning("Studio {TenantId} named by hosting request draft {DraftId} of {ActorId} was not found.", dto.StudioTenantId.Value, draftId, actorId);
            return null;
        }

        return new HostingRequestDraftDetail(
            dto.Id.Value, dto.StudioTenantId.Value, studio.Name, dto.Title, dto.StartUtc, dto.EndUtc, dto.Capacity, dto.Discipline, dto.PriceKopecks, dto.Description, dto.Format,
            dto.MeetingLink, dto.PaymentTerms);
    }

    public async Task ReviseRequestDraftAsync(PlatformActorId actorId, Guid draftId, HostingRequestDraft draft, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await ReviseAsync(scope, actorId, draftId, draft, cancellationToken).ConfigureAwait(false);
    }

    public async Task SendExistingRequestDraftAsync(PlatformActorId actorId, Guid draftId, HostingRequestDraft draft, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();

        // The studio is the one the stored draft names, never one the caller passes: a send cannot be pointed at another studio.
        var stored = await scope.ServiceProvider.GetRequiredService<GetOwnHostingRequestDraftHandler>()
            .HandleAsync(new GetOwnHostingRequestDraftQuery(new ScheduleSlotId(draftId), actorId), cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("schedule.slot_not_found");

        var askable = await ReadRequestableAsync(scope, actorId, cancellationToken).ConfigureAwait(false);
        if (askable.All(s => s.TenantId != stored.StudioTenantId.Value))
            throw new InvalidOperationException(DomainErrorCodes.SlotHosting.StudioNotAskable);

        await ReviseAsync(scope, actorId, draftId, draft, cancellationToken).ConfigureAwait(false);
        await scope.ServiceProvider.GetRequiredService<SendSlotHostingRequestFromDraftHandler>()
            .HandleAsync(new SendSlotHostingRequestFromDraftCommand(new ScheduleSlotId(draftId), actorId), cancellationToken).ConfigureAwait(false);
    }

    private static Task ReviseAsync(AsyncServiceScope scope, PlatformActorId actorId, Guid draftId, HostingRequestDraft draft, CancellationToken cancellationToken) =>
        scope.ServiceProvider.GetRequiredService<ReviseHostingRequestDraftHandler>().HandleAsync(
            new ReviseHostingRequestDraftCommand(
                new ScheduleSlotId(draftId), actorId, draft.Title, draft.StartUtc, draft.EndUtc, draft.Seats, draft.Discipline, draft.PriceKopecks, draft.Description, draft.Format,
                draft.MeetingLink, draft.Terms),
            cancellationToken);

    private static async Task<Guid> CreateDraftAsync(AsyncServiceScope scope, PlatformActorId actorId, Guid studioTenantId, HostingRequestDraft draft, CancellationToken cancellationToken)
    {
        var id = await scope.ServiceProvider.GetRequiredService<CreateScheduleSlotDraftHandler>().HandleAsync(
            new CreateScheduleSlotDraftCommand(
                TenantId: null, draft.Title, CreatedByActorId: actorId, StartUtc: draft.StartUtc, EndUtc: draft.EndUtc, Capacity: draft.Seats, Discipline: draft.Discipline,
                PriceKopecks: draft.PriceKopecks, Description: draft.Description, Format: draft.Format, MeetingLink: draft.MeetingLink,
                Organizer: SlotOrganizer.HostStudio(new TenantId(studioTenantId)), PaymentTerms: draft.Terms),
            cancellationToken).ConfigureAwait(false);
        return id.Value;
    }
}
