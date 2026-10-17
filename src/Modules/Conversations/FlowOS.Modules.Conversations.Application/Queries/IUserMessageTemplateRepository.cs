// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Conversations.Domain.Aggregates;
using FlowOS.Modules.Conversations.Domain.ValueObjects;

namespace FlowOS.Modules.Conversations.Application.Queries;

/// <summary>
/// Reads and writes of user templates, always BY OWNER: there is no read that is not scoped to the party asking (the aggregate has no
/// scope marker, so nothing else would scope it). The caller has already been checked as able to act as that party.
/// </summary>
public interface IUserMessageTemplateRepository
{
    Task<UserMessageTemplate?> FindAsync(UserMessageTemplateId id, ConversationParty owner, CancellationToken cancellationToken);

    /// <summary>The owner's templates, by title.</summary>
    Task<IReadOnlyList<UserMessageTemplate>> ListAsync(ConversationParty owner, CancellationToken cancellationToken);

    Task<int> CountAsync(ConversationParty owner, CancellationToken cancellationToken);

    /// <summary>Is a template of this owner already titled so (compared by <see cref="TemplateTitle.Key"/>), other than <paramref name="exceptId"/>?</summary>
    Task<bool> TitleTakenAsync(ConversationParty owner, string titleKey, UserMessageTemplateId? exceptId, CancellationToken cancellationToken);

    Task AddAsync(UserMessageTemplate template, CancellationToken cancellationToken);

    void Remove(UserMessageTemplate template);

    /// <summary>Removes every template the owner has (a deleted account: D24-Q7). Idempotent.</summary>
    Task RemoveAllOfAsync(ConversationParty owner, CancellationToken cancellationToken);

    /// <summary>Saves; the database's unique (owner, title) index is the last word on a title two requests chose at once.</summary>
    Task SaveChangesAsync(CancellationToken cancellationToken);
}

/// <summary>Raised by the repository when the unique (owner, title) index refuses a save: a second request took the same title first.</summary>
public sealed class TemplateTitleAlreadyTakenException : Exception
{
    private const string Key = "conversations.template_title_taken";

    public TemplateTitleAlreadyTakenException() : base(Key)
    {
    }

    public TemplateTitleAlreadyTakenException(string message) : base(message)
    {
    }

    public TemplateTitleAlreadyTakenException(string message, Exception innerException) : base(message, innerException)
    {
    }
}
