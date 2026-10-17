// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Conversations.Application.Commands;
using FlowOS.Modules.Conversations.Application.Queries;
using FlowOS.Modules.Conversations.Domain.ValueObjects;

namespace FlowOS.Web.Conversations;

// One template as the picker shows it. `Substitutions` are the keys its body carries (name, space, class, time), so the screen can say what it fills.
public sealed record UserTemplateRow(Guid Id, string Title, string Body, IReadOnlyList<string> Substitutions);

// #7450 (D24-C3, DEC-363). The templates of ONE owner — the person themselves, or a space they are the owner or an administrator of — through the
// Conversations handlers, each of which asks `PartyAccess` first: a person only as themselves, a space only by its owner and administrators. The
// caller says WHICH side it acts as (`actingForSpaceId` null = as themselves), the same shape `IConversationsClient` has, so a conversation as a space
// shows that space's templates and a conversation as a person shows the person's. A refusal comes back as its domain key (`conversations.template_*`),
// never raw to the person; a template that is not the owner's is NotFound — the same answer as a missing one.
//
// Resolved per operation from a fresh scope (ADR-0014, #2453): the picker lives inside the conversation page, which reads on the same circuit.
public interface IUserTemplatesClient
{
    Task<ConversationsResult<IReadOnlyList<UserTemplateRow>>> ListAsync(Guid actorId, Guid? actingForSpaceId, CancellationToken cancellationToken);

    Task<ConversationsResult<Guid>> CreateAsync(Guid actorId, Guid? actingForSpaceId, string? title, string? body, CancellationToken cancellationToken);

    Task<ConversationsResult<bool>> UpdateAsync(
        Guid actorId, Guid? actingForSpaceId, Guid templateId, string? title, string? body, CancellationToken cancellationToken);

    Task<ConversationsResult<bool>> DeleteAsync(Guid actorId, Guid? actingForSpaceId, Guid templateId, CancellationToken cancellationToken);
}

public sealed class UserTemplatesClient : IUserTemplatesClient
{
    private readonly IServiceScopeFactory _scopeFactory;

    public UserTemplatesClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<ConversationsResult<IReadOnlyList<UserTemplateRow>>> ListAsync(
        Guid actorId, Guid? actingForSpaceId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        try
        {
            var views = await scope.ServiceProvider.GetRequiredService<ListUserTemplatesHandler>()
                .HandleAsync(new ListUserTemplatesQuery(new PlatformActorId(actorId), OwnerOf(actorId, actingForSpaceId)), cancellationToken)
                .ConfigureAwait(false);
            return ConversationsResult<IReadOnlyList<UserTemplateRow>>.Success(
                [.. views.Select(v => new UserTemplateRow(v.Id.Value, v.Title, v.Body, v.Substitutions))]);
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return ConversationsResult<IReadOnlyList<UserTemplateRow>>.Refused(ex.Message);
        }
    }

    public async Task<ConversationsResult<Guid>> CreateAsync(
        Guid actorId, Guid? actingForSpaceId, string? title, string? body, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        try
        {
            var id = await scope.ServiceProvider.GetRequiredService<CreateUserTemplateHandler>()
                .HandleAsync(new CreateUserTemplateCommand(new PlatformActorId(actorId), OwnerOf(actorId, actingForSpaceId), title, body), cancellationToken)
                .ConfigureAwait(false);
            return ConversationsResult<Guid>.Success(id.Value);
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return ConversationsResult<Guid>.Refused(ex.Message);
        }
    }

    public async Task<ConversationsResult<bool>> UpdateAsync(
        Guid actorId, Guid? actingForSpaceId, Guid templateId, string? title, string? body, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        try
        {
            await scope.ServiceProvider.GetRequiredService<UpdateUserTemplateHandler>()
                .HandleAsync(
                    new UpdateUserTemplateCommand(
                        new PlatformActorId(actorId), OwnerOf(actorId, actingForSpaceId), new UserMessageTemplateId(templateId), title, body),
                    cancellationToken)
                .ConfigureAwait(false);
            return ConversationsResult<bool>.Success(true);
        }
        catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Conversations.TemplateNotFound)
        {
            return ConversationsResult<bool>.NotFound();
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return ConversationsResult<bool>.Refused(ex.Message);
        }
    }

    public async Task<ConversationsResult<bool>> DeleteAsync(Guid actorId, Guid? actingForSpaceId, Guid templateId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        try
        {
            await scope.ServiceProvider.GetRequiredService<DeleteUserTemplateHandler>()
                .HandleAsync(
                    new DeleteUserTemplateCommand(new PlatformActorId(actorId), OwnerOf(actorId, actingForSpaceId), new UserMessageTemplateId(templateId)),
                    cancellationToken)
                .ConfigureAwait(false);
            return ConversationsResult<bool>.Success(true);
        }
        catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Conversations.TemplateNotFound)
        {
            return ConversationsResult<bool>.NotFound();
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return ConversationsResult<bool>.Refused(ex.Message);
        }
    }

    private static ConversationParty OwnerOf(Guid actorId, Guid? actingForSpaceId) =>
        actingForSpaceId is { } space ? ConversationParty.Space(new TenantId(space)) : ConversationParty.Person(new PlatformActorId(actorId));
}
