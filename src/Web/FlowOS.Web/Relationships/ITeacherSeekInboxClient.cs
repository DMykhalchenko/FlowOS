// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;

namespace FlowOS.Web.Relationships;

// What a teacher reads of a space's request: the space by name and place, and the terms. «Попит · N» is the count the host gave, if any.
public sealed record TeacherSeekOfferDto(
    Guid RequestId, string SpaceName, string? Area, string Discipline, SessionFormat Format, SeekWhen When,
    TeacherSeekArrangement Arrangement, int? DemandCount);

// Where a teacher goes after «Відгукнутися»: the conversation with the space that asked (#12156 layer 5b, board ChatSeekResponse).
public sealed record TeacherSeekAnswerDto(Guid SpaceId, string Discipline);

// «Шукаю», kind 2 (D52-X63c, #12156 layer 4, board SpaceSeekTeacherSheet): the teacher's side of one request. ADR-0014: each operation resolves its handlers from a fresh child scope.
public interface ITeacherSeekInboxClient
{
    // Null when the request is gone, closed, not for this teacher, or already answered by them.
    Task<TeacherSeekOfferDto?> GetAsync(PlatformActorId teacher, Guid requestId, CancellationToken cancellationToken);

    Task<TeacherSeekAnswerDto> RespondAsync(PlatformActorId teacher, Guid requestId, CancellationToken cancellationToken);

    Task DismissAsync(PlatformActorId teacher, Guid requestId, CancellationToken cancellationToken);
}

public sealed class TeacherSeekInboxClient(IServiceScopeFactory scopeFactory, TimeProvider clock) : ITeacherSeekInboxClient
{
    public async Task<TeacherSeekOfferDto?> GetAsync(PlatformActorId teacher, Guid requestId, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        if (await ReachedAsync(sp, teacher, requestId, cancellationToken).ConfigureAwait(false) is not { } reached)
            return null;

        var (request, space) = reached;
        var answered = await sp.GetRequiredService<ITeacherSeekRepository>().FindResponseAsync(request.Id, teacher, cancellationToken).ConfigureAwait(false);
        return answered is null
            ? new TeacherSeekOfferDto(request.Id.Value, space.Name, space.Area, request.Discipline, request.Format, request.When, request.Arrangement, request.DemandCount)
            : null;
    }

    public async Task<TeacherSeekAnswerDto> RespondAsync(PlatformActorId teacher, Guid requestId, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var request = await RequireReachedAsync(sp, teacher, requestId, cancellationToken).ConfigureAwait(false);
        await sp.GetRequiredService<RespondToTeacherSeekRequestHandler>()
            .HandleAsync(new RespondToTeacherSeekRequestCommand(new TeacherSeekRequestId(requestId), teacher), cancellationToken).ConfigureAwait(false);
        await CloseRowAsync(sp, teacher, requestId, asDone: true, cancellationToken).ConfigureAwait(false);
        return new TeacherSeekAnswerDto(request.TenantId.Value, request.Discipline);
    }

    public async Task DismissAsync(PlatformActorId teacher, Guid requestId, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        await RequireReachedAsync(sp, teacher, requestId, cancellationToken).ConfigureAwait(false);
        await sp.GetRequiredService<DismissTeacherSeekRequestHandler>()
            .HandleAsync(new DismissTeacherSeekRequestCommand(new TeacherSeekRequestId(requestId), teacher), cancellationToken).ConfigureAwait(false);
        await CloseRowAsync(sp, teacher, requestId, asDone: false, cancellationToken).ConfigureAwait(false);
    }

    // The handlers check the request is open; whether the request is FOR this teacher is the host's rule (discipline, city), so the client asks it — a request id taken from elsewhere answers nothing.
    private async Task<FlowOS.Modules.Relationships.Domain.Aggregates.TeacherSeekRequest> RequireReachedAsync(
        IServiceProvider sp, PlatformActorId teacher, Guid requestId, CancellationToken cancellationToken) =>
        await ReachedAsync(sp, teacher, requestId, cancellationToken).ConfigureAwait(false) is { } reached
            ? reached.Request
            : throw new InvalidOperationException(DomainErrorCodes.Relationships.TeacherSeekNotFound);

    private async Task<(FlowOS.Modules.Relationships.Domain.Aggregates.TeacherSeekRequest Request, TeacherSeekReach.SpaceOfRequest Space)?> ReachedAsync(
        IServiceProvider sp, PlatformActorId teacher, Guid requestId, CancellationToken cancellationToken)
    {
        var request = await sp.GetRequiredService<ITeacherSeekRepository>().FindRequestForAnswerAsync(new TeacherSeekRequestId(requestId), cancellationToken).ConfigureAwait(false);
        if (request is null || !request.IsOpenAt(clock.GetUtcNow()))
            return null;

        var profile = await sp.GetRequiredService<IPractitionerProfileRepository>().FindByActorAsync(teacher, cancellationToken).ConfigureAwait(false);
        var reach = sp.GetRequiredService<TeacherSeekReach>();
        if (profile is null || !await reach.ReachesAsync(request, profile, cancellationToken).ConfigureAwait(false))
            return null;

        return await reach.SpaceAsync(request.TenantId, cancellationToken).ConfigureAwait(false) is { } space ? (request, space) : null;
    }

    // The person's own answer closes their row now, not when the outbox gets to the event: a «Не цікаво» is a row the person put away, an answer one they did.
    private async Task CloseRowAsync(IServiceProvider sp, PlatformActorId teacher, Guid requestId, bool asDone, CancellationToken cancellationToken) =>
        await sp.GetRequiredService<ResolveActionItemsHandler>().HandleAsync(
            new ResolveActionItemsCommand(
                ActionItemType.TeacherSeekRequest, ActionItemSubjectKind.TeacherSeekRequest, requestId, clock.GetUtcNow(),
                RecipientRef: ActionItemRecipient.From(RecipientRef.ForActor(teacher.Value)).Value, AsExpired: !asDone, ClosedBy: ActionItemClosedBy.Person),
            cancellationToken).ConfigureAwait(false);
}
