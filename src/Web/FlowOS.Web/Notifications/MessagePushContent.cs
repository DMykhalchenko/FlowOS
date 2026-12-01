// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Conversations.Application.Queries;
using FlowOS.Modules.Conversations.Domain.Events;
using FlowOS.Web.Conversations;

namespace FlowOS.Web.Notifications;

internal sealed class MessagePushContent(IServiceProvider services, ILogger<MessagePushContent> logger) : IMessagePushContent
{
    /// <summary>The longest line a push carries (D52-X30): about this many characters of the text, then an ellipsis.</summary>
    internal const int MaxBodyLength = 120;

    // The message just sent is among the newest of its thread; a replay long after more were written finds nothing and the push reads by its template.
    private const int Window = 20;

    public async Task<MessagePushText?> ForMessageAsync(MessageSent sent, CancellationToken cancellationToken)
    {
        try
        {
            var message = (await services.GetRequiredService<IConversationRepository>()
                .GetMessagesAsync(sent.ConversationId, null, Window, cancellationToken).ConfigureAwait(false))
                .FirstOrDefault(m => m.Id == sent.MessageId);
            if (message is null || message.IsRedacted)
                return null;

            if (sent.OnBehalfOf.IsPlatform)
                return await ComposeFromSupportAsync(sent.Author, message.Text, cancellationToken).ConfigureAwait(false);

            var space = sent.OnBehalfOf.IsSpace ? new TenantId(sent.OnBehalfOf.Id) : (TenantId?)null;
            return await ComposeAsync(sent.Author, space, message.Text, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "The text of message {MessageId} could not be read for its push; it goes by its template.", sent.MessageId.Value);
            return null;
        }
    }

    public async Task<MessagePushText?> ForTeamMessageAsync(TeamMessagePosted posted, CancellationToken cancellationToken)
    {
        try
        {
            var message = (await services.GetRequiredService<ITeamConversationRepository>()
                .GetMessagesAsync(posted.TenantId, posted.ConversationId, null, Window, cancellationToken).ConfigureAwait(false))
                .FirstOrDefault(m => m.Id == posted.MessageId);
            if (message is null || message.IsRedacted)
                return null;

            // The team chat belongs to the space, so the space is always named: «Марія · Простір Дихання».
            return await ComposeAsync(posted.Author, posted.TenantId, message.Text, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            logger.LogWarning(ex, "The text of team message {MessageId} could not be read for its push; it goes by its template.", posted.MessageId.Value);
            return null;
        }
    }

    // DEC-425: «Данило · Підтримка FlowOS» — the operator's first name and the platform's name, never a surname or an id; with no first name, the platform's name alone.
    private async Task<MessagePushText?> ComposeFromSupportAsync(PlatformActorId @operator, string text, CancellationToken cancellationToken)
    {
        var body = Excerpt(text);
        if (body is null)
            return null;

        var first = await services.GetRequiredService<FlowOS.Modules.Conversations.Application.ISupportOperatorNameReader>()
            .ReadFirstNameAsync(@operator, cancellationToken).ConfigureAwait(false);
        return new MessagePushText(string.IsNullOrWhiteSpace(first) ? SupportThread.Title : $"{first} · {SupportThread.Title}", body);
    }

    private async Task<MessagePushText?> ComposeAsync(PlatformActorId author, TenantId? space, string text, CancellationToken cancellationToken)
    {
        var body = Excerpt(text);
        if (body is null)
            return null;

        // One name for a person in every place: the profile's (owner 2026-11-03), through the same book the inbox uses.
        var names = new ConversationsClient.NameBook(services, cancellationToken);
        var who = await names.PersonAsync(author).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(who))
            return null;

        var spaceName = space is { } s ? await names.SpaceAsync(s).ConfigureAwait(false) : null;
        return new MessagePushText(string.IsNullOrWhiteSpace(spaceName) ? who : $"{who} · {spaceName}", body);
    }

    /// <summary>The start of the text, on one line, at most <see cref="MaxBodyLength"/> characters; null for a text with nothing in it.</summary>
    internal static string? Excerpt(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
            return null;

        var line = string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries));
        if (line.Length <= MaxBodyLength)
            return line;

        // Cut at the last space inside the limit so a word is not halved; a single longer word is cut where it stands.
        var cut = line.LastIndexOf(' ', MaxBodyLength - 1);
        return line[..(cut > MaxBodyLength / 2 ? cut : MaxBodyLength - 1)].TrimEnd() + "…";
    }
}
