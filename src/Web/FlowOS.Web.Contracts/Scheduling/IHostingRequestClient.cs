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
