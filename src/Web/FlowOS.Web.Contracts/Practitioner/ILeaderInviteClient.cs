// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Collaborations;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Admin;
using FlowOS.Web.Components;
using FlowOS.Web.Profile;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Practitioner;

// «Запросити викладача» of «Ведучі» (#9352, boards LeadersInviteSheet, DeskLeadersInvite; the design chat 03.11): where a space offers collaboration to a person who ALREADY has a FlowOS account.
public enum TeacherInviteState
{
    // The studio may invite them.
    Invitable,

    // An invitation is out and waits for an answer: «запрошено · чекає».
    Pending,

    // They already lead in this space: «веде у вас», no button.
    Ours,
}

// A person in the search of the invitation. `AvatarRef` is the person's face (null → the letter), `CollaborationId` is the standing with this space when there is one — what the card of an invited teacher withdraws.
public sealed record TeacherInviteRow(
    Guid ProfileId,
    Guid ActorId,
    string DisplayName,
    string? AvatarRef,
    IReadOnlyList<string> Disciplines,
    string? City,
    TeacherInviteState State,
    Guid? CollaborationId = null,
    DateTimeOffset? InvitedAtUtc = null,
    // #9444 — the teacher's public page (`/p/{Slug}`), for the link «Профіль викладача ›» of a request's sheet; set only for a request.
    string? Slug = null);

public interface ILeaderInviteClient
{
    // With no query: the teachers whose practices the space welcomes. With one: the name is searched among ALL (the catalogue's rule — a teacher with a public page only). A person the space already works with carries its state.
    Task<IReadOnlyList<TeacherInviteRow>> SearchAsync(TenantId tenantId, string? query, CancellationToken cancellationToken);

    // The invitations this space sent that wait for an answer — the rows «запрошення надіслано · чекає» of «Викладачі».
    Task<IReadOnlyList<TeacherInviteRow>> GetInvitedAsync(TenantId tenantId, CancellationToken cancellationToken);

    // The requests teachers sent THIS space (from «Знайти простір»): the rows of the section «Запити від викладачів» of «Ведучі» (#9444). The mirror of GetInvitedAsync — an invitation the space sent is not here.
    Task<IReadOnlyList<TeacherInviteRow>> GetRequestsAsync(TenantId tenantId, CancellationToken cancellationToken);

    // Only the space answers a request (DEC-129); `answeredBy` is the CALLER's own identities and the aggregate refuses the other side.
    Task AnswerRequestAsync(Guid collaborationId, bool accept, CollaborationParty answeredBy, CancellationToken cancellationToken);

    // `invitedBy` is the CALLER's own identities (CollaborationPartyResolver.From(user)): StudioCollaboration.Invite decides which side that makes them, and refuses the owner inviting themself only when it sees both their actor id and the tenant.
    Task InviteAsync(TenantId tenantId, CollaborationParty invitedBy, Guid profileId, Guid actorId, CancellationToken cancellationToken);

    // From the card of an invited teacher, never from the search; only the side that sent it may take it back (the aggregate's own rule).
    Task WithdrawAsync(Guid collaborationId, CollaborationParty withdrawnBy, CancellationToken cancellationToken);

    // «Відгукнулись · N» under the open «Шукаємо викладача» of «Ведучі» (D52-X63c, #12156): the teachers who answered one request, oldest first, each with the same state the search of the
    // invitation gives them — «Запросити» for a person the space may invite, none for one who already leads here. Only the owner or an administrator reads it (the handler checks).
    Task<IReadOnlyList<TeacherInviteRow>> GetSeekRespondersAsync(PlatformActorId actor, TenantId tenantId, TeacherSeekRequestId request, CancellationToken cancellationToken) =>
        throw new NotSupportedException();
}
