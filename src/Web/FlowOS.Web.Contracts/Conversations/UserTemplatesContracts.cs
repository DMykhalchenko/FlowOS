// SPDX-License-Identifier: Apache-2.0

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
