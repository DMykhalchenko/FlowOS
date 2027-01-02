// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Conversations.Domain.ValueObjects;

namespace FlowOS.Modules.Conversations.Application.Queries;

/// <summary>What a person takes with them in «Забрати копію даних» (D38-D1): their conversations, THEIR OWN messages and THEIR OWN templates (DEC-363, owner 2026-10-17).</summary>
public sealed record ExportConversationsQuery(PlatformActorId Person);

/// <summary>A thread the person was in. The counterpart is named by party only — a person's id, a space's id — never by anything else.</summary>
public sealed record ExportedConversation(
    ConversationId Id,
    ConversationParty Counterpart,
    DateTimeOffset StartedAt,
    bool IsReadOnly,
    bool IsBlockedByPerson = false);

/// <summary>A message the person wrote — on their own behalf or for a space. The counterpart's messages are not theirs to take.</summary>
public sealed record ExportedMessage(
    MessageId Id,
    ConversationId ConversationId,
    ConversationParty OnBehalfOf,
    string Text,
    DateTimeOffset SentAt,
    MessageContext? Context = null);

/// <summary>A template the person wrote for themselves. A space's templates are the space's, not the person's, and are not read here.</summary>
public sealed record ExportedTemplate(UserMessageTemplateId Id, string Title, string Body, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt);

/// <summary>A message the person wrote in the team chat of a space (DEC-397) — as themselves or, for an owner or administrator, for the space. Other members' messages are not theirs to take.</summary>
public sealed record ExportedTeamMessage(MessageId Id, Guid SpaceId, bool OnBehalfOfSpace, string Text, DateTimeOffset SentAt, MessageContext? Context = null);

/// <summary>A complaint the person sent (#14135). Who it was about is named by party only; what they wrote with it is a message of their support thread.</summary>
public sealed record ExportedReport(ConversationId ConversationId, MessageId? MessageId, ConversationParty Reported, MessageReportReason Reason, DateTimeOffset CreatedAt);

public sealed record ConversationsExport(
    IReadOnlyList<ExportedConversation> Conversations,
    IReadOnlyList<ExportedMessage> Messages,
    IReadOnlyList<ExportedTemplate> Templates,
    IReadOnlyList<ExportedTeamMessage>? TeamMessages = null,
    IReadOnlyList<ExportedReport>? Reports = null)
{
    public bool IsEmpty => Conversations.Count == 0 && Messages.Count == 0 && Templates.Count == 0 && (TeamMessages?.Count ?? 0) == 0 && (Reports?.Count ?? 0) == 0;
}

public sealed class ExportConversationsHandler
{
    private const int PageSize = 200;

    private readonly IConversationRepository _conversations;
    private readonly IUserMessageTemplateRepository _templates;

    private readonly ITeamConversationRepository? _teamChats;

    public ExportConversationsHandler(IConversationRepository conversations, IUserMessageTemplateRepository templates, ITeamConversationRepository? teamChats = null)
    {
        _conversations = conversations;
        _templates = templates;
        _teamChats = teamChats;
    }

    public async Task<ConversationsExport> HandleAsync(ExportConversationsQuery query, CancellationToken cancellationToken)
    {
        var party = ConversationParty.Person(query.Person);

        var threads = new List<ExportedConversation>();
        for (var skip = 0; ; skip += PageSize)
        {
            var page = await _conversations.ListForParticipantAsync(party, skip, PageSize, cancellationToken).ConfigureAwait(false);
            threads.AddRange(page.Select(c => new ExportedConversation(
                c.Id,
                c.PartyA == party ? c.PartyB : c.PartyA,
                c.StartedAt,
                c.IsReadOnly,
                c.IsBlockedBy(party))));
            if (page.Count < PageSize)
                break;
        }

        var messages = new List<ExportedMessage>();
        for (var skip = 0; ; skip += PageSize)
        {
            var page = await _conversations.GetMessagesByAuthorAsync(query.Person, skip, PageSize, cancellationToken).ConfigureAwait(false);
            // A message the person's own erasure already redacted has no text left to hand over.
            messages.AddRange(page.Where(m => !m.IsRedacted)
                .Select(m => new ExportedMessage(m.Id, m.ConversationId, m.OnBehalfOf, m.Text, m.SentAt, m.Context)));
            if (page.Count < PageSize)
                break;
        }

        // A template holds the person's own words, so it is theirs to take; it is read by owner, so a space's are never reached from here.
        var templates = (await _templates.ListAsync(party, cancellationToken).ConfigureAwait(false))
            .Select(t => new ExportedTemplate(t.Id, t.Title, t.Body, t.CreatedAt, t.UpdatedAt))
            .ToList();

        // The person's own words in the team chats of every space (DEC-397); a message their erasure already redacted has nothing left to hand over.
        var teamMessages = new List<ExportedTeamMessage>();
        if (_teamChats is not null)
        {
            for (var skip = 0; ; skip += PageSize)
            {
                var page = await _teamChats.GetMessagesByAuthorAsync(query.Person, skip, PageSize, cancellationToken).ConfigureAwait(false);
                teamMessages.AddRange(page.Where(m => !m.IsRedacted)
                    .Select(m => new ExportedTeamMessage(m.Id, m.TenantId.Value, m.OnBehalfOfSpace, m.Text, m.SentAt, m.Context)));
                if (page.Count < PageSize)
                    break;
            }
        }

        var reports = (await _conversations.GetReportsByAsync(query.Person, cancellationToken).ConfigureAwait(false))
            .Select(r => new ExportedReport(r.ConversationId, r.MessageId, r.Reported, r.Reason, r.CreatedAt))
            .ToList();

        return new ConversationsExport(threads, messages, templates, teamMessages, reports);
    }
}
