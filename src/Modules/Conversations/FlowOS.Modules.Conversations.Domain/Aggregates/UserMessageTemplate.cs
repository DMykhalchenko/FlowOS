// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Events;
using FlowOS.Modules.Conversations.Domain.ValueObjects;

namespace FlowOS.Modules.Conversations.Domain.Aggregates;

/// <summary>
/// A text a person or a space keeps to start a message from (D24-C3, DEC-262 item 12, DEC-363): a title for the picker and a body with
/// substitutions. A template is a DRAFT — choosing one puts its text in the input field to be edited before it is sent; it never sends
/// anything and nothing is sent «by a template». An aggregate root with **no scope marker**, for the reason <see cref="Conversation"/>
/// has none: its owner is a <see cref="ConversationParty"/>, a person or a space, and a space's templates are the space's — what the
/// owner and the administrators see (D24-I4, DEC-257). It raises no domain event: nothing subscribes to a draft being saved.
/// </summary>
public sealed class UserMessageTemplate : IHasDomainEvents
{
    /// <summary>How many templates one owner may keep: a stop for a runaway client, not a quota product.</summary>
    public const int MaxPerOwner = 50;

    private readonly List<object> _domainEvents = [];

    private UserMessageTemplate() { }

    public UserMessageTemplateId Id { get; private set; }

    public ConversationParty Owner { get; private set; }

    public string Title { get; private set; } = string.Empty;

    /// <summary>The title in the form two titles are compared by; unique per owner.</summary>
    public string TitleKey { get; private set; } = string.Empty;

    public string Body { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public IReadOnlyCollection<object> DomainEvents => _domainEvents;

    public void ClearDomainEvents() => _domainEvents.Clear();

    public static UserMessageTemplate Create(ConversationParty owner, string? title, string? body, DateTimeOffset now)
    {
        var parsedTitle = TemplateTitle.Create(title);
        var parsedBody = TemplateBody.Create(body);

        return new UserMessageTemplate
        {
            Id = UserMessageTemplateId.New(),
            Owner = owner,
            Title = parsedTitle.Value,
            TitleKey = parsedTitle.Key,
            Body = parsedBody.Value,
            CreatedAt = now,
            UpdatedAt = now,
        };
    }

    public void Edit(string? title, string? body, DateTimeOffset now)
    {
        var parsedTitle = TemplateTitle.Create(title);
        var parsedBody = TemplateBody.Create(body);

        Title = parsedTitle.Value;
        TitleKey = parsedTitle.Key;
        Body = parsedBody.Value;
        UpdatedAt = now;
    }

    /// <summary>The body with the substitutions the context knows put in; the rest stay as written (see <see cref="TemplateBody.Fill"/>). Reading does not re-validate: see <see cref="TemplateBody.FromStored"/>.</summary>
    public string Fill(IReadOnlyDictionary<string, string> values) => TemplateBody.FromStored(Body).Fill(values);
}
