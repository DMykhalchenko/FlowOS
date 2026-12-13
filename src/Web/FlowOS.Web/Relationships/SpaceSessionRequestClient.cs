// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Localization;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Web.Relationships;

// The sheet of a request that names a space and no teacher (board SpaceInterestSheet, D52-X63z, #12806).
public sealed record SpaceSessionRequest(
    Guid Id,
    PlatformActorId StudentId,
    string StudentName,
    SessionFormat Format,
    string? Discipline,
    string? DisciplineName,
    SeekWhen When);

public interface ISpaceSessionRequestClient
{
    // Null when there is nothing for this person to answer. A request that is no longer open also closes its stored «Потребує дії» item here.
    Task<SpaceSessionRequest?> GetAsync(PlatformActorId actor, Guid requestId, CancellationToken cancellationToken);

    Task DeclineAsync(PlatformActorId actor, Guid requestId, CancellationToken cancellationToken);
}

// ADR-0014: a fresh DI child scope per call.
internal sealed class SpaceSessionRequestClient(IServiceScopeFactory scopeFactory, IDisciplineTaxonomyReader taxonomy, TimeProvider clock) : ISpaceSessionRequestClient
{
    public async Task<SpaceSessionRequest?> GetAsync(PlatformActorId actor, Guid requestId, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var request = await sp.GetRequiredService<GetSessionRequestAnswerableHandler>()
            .HandleAsync(new GetSessionRequestAnswerableQuery(actor, SessionInterestRequestId.From(requestId)), cancellationToken).ConfigureAwait(false);
        if (request is null)
            return null;

        if (!request.IsOpen)
        {
            await sp.GetRequiredService<ResolveActionItemsHandler>().HandleAsync(
                new ResolveActionItemsCommand(ActionItemType.SessionRequest, ActionItemSubjectKind.SessionInterestRequest, requestId, clock.GetUtcNow(), AsExpired: true),
                cancellationToken).ConfigureAwait(false);
            return null;
        }

        if (!request.ToSpace)
            return null;

        var name = (await sp.GetRequiredService<IStudentProfileRepository>().FindByActorAsync(request.StudentId, cancellationToken).ConfigureAwait(false))?.DisplayName;

        return new SpaceSessionRequest(
            request.Id,
            request.StudentId,
            string.IsNullOrWhiteSpace(name) ? SessionInterestFormatter.StudentFallback() : name.Trim(),
            request.Format,
            request.Discipline,
            request.Discipline is { } d ? DisciplineDisplayName.Resolve(d, taxonomy.GetAll()) : null,
            request.When);
    }

    public async Task DeclineAsync(PlatformActorId actor, Guid requestId, CancellationToken cancellationToken)
    {
        await using var scope = scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<DeclineSpaceSessionInterestHandler>()
            .HandleAsync(new DeclineSpaceSessionInterestCommand(actor, SessionInterestRequestId.From(requestId)), cancellationToken).ConfigureAwait(false);
    }
}
