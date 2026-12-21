// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Conversations.Application.Commands;
using FlowOS.Modules.Conversations.Application.Queries;
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Tenants;

namespace FlowOS.Web.Conversations;

public sealed class TeamChatClient : ITeamChatClient
{
    private const int PageSize = 30;
    private const int MemberNamesShown = 5;

    private readonly IServiceScopeFactory _scopeFactory;

    public TeamChatClient(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public async Task<ConversationsResult<IReadOnlyList<TeamChatRow>>> ListAsync(Guid actorId, IReadOnlyCollection<Guid> spaceIds, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var reader = new PlatformActorId(actorId);
        var names = new ConversationsClient.NameBook(sp, cancellationToken);

        var summaries = await sp.GetRequiredService<ListTeamChatsHandler>()
            .HandleAsync(new ListTeamChatsQuery(reader, [.. spaceIds.Select(id => new TenantId(id))]), cancellationToken).ConfigureAwait(false);

        var rows = new List<TeamChatRow>();
        foreach (var summary in summaries)
        {
            var space = ConversationParty.Space(summary.Space);
            var last = summary.Last;
            rows.Add(new TeamChatRow(
                summary.Space.Value,
                await names.SpaceAsync(summary.Space).ConfigureAwait(false),
                await names.FaceAsync(space).ConfigureAwait(false),
                summary.ChatId?.Value,
                last is null || last.IsRedacted ? null : await names.PersonAsync(new PlatformActorId(last.Author)).ConfigureAwait(false),
                last is not null && last.Author == actorId,
                last?.Text,
                last?.IsRedacted ?? false,
                last?.SentAt,
                summary.Unread));
        }

        return ConversationsResult<IReadOnlyList<TeamChatRow>>.Success(rows);
    }

    public async Task<bool> IsMemberOfChatAsync(Guid actorId, Guid chatId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        return await scope.ServiceProvider.GetRequiredService<GetTeamThreadByIdHandler>()
            .IsMemberAsync(new PlatformActorId(actorId), new TeamConversationId(chatId), cancellationToken).ConfigureAwait(false);
    }

    public async Task<ConversationsResult<TeamChatThread>> OpenAsync(Guid actorId, Guid chatId, string? olderThanToken, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        try
        {
            var view = await sp.GetRequiredService<GetTeamThreadByIdHandler>()
                .HandleAsync(new GetTeamThreadByIdQuery(new PlatformActorId(actorId), new TeamConversationId(chatId), DecodeCursor(olderThanToken), PageSize), cancellationToken)
                .ConfigureAwait(false);
            return ConversationsResult<TeamChatThread>.Success(await ThreadAsync(sp, actorId, view.Space!.Value.Value, view, cancellationToken).ConfigureAwait(false));
        }
        catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Conversations.NotAParticipant)
        {
            return ConversationsResult<TeamChatThread>.NotFound();
        }
    }

    public async Task<ConversationsResult<IReadOnlyList<ChatSearchHit>>> SearchAsync(Guid actorId, Guid chatId, string? text, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();

        try
        {
            var hits = await scope.ServiceProvider.GetRequiredService<SearchTeamMessagesHandler>()
                .HandleAsync(new SearchTeamMessagesQuery(new PlatformActorId(actorId), new TeamConversationId(chatId), text), cancellationToken)
                .ConfigureAwait(false);
            return ConversationsResult<IReadOnlyList<ChatSearchHit>>.Success([.. hits.Select(h => new ChatSearchHit(h.Id.Value, h.SentAt))]);
        }
        catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Conversations.NotAParticipant)
        {
            return ConversationsResult<IReadOnlyList<ChatSearchHit>>.NotFound();
        }
    }

    public async Task<ConversationsResult<TeamChatThread>> OpenForSpaceAsync(Guid actorId, Guid spaceId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var space = new TenantId(spaceId);

        try
        {
            var view = await sp.GetRequiredService<GetTeamThreadHandler>()
                .HandleAsync(new GetTeamThreadQuery(new PlatformActorId(actorId), space, null, PageSize), cancellationToken).ConfigureAwait(false);
            return ConversationsResult<TeamChatThread>.Success(await ThreadAsync(sp, actorId, spaceId, view, cancellationToken).ConfigureAwait(false));
        }
        catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Conversations.NotAParticipant)
        {
            return ConversationsResult<TeamChatThread>.NotFound();
        }
    }

    public async Task<ConversationsResult<Guid>> SendAsync(Guid actorId, Guid spaceId, string text, IReadOnlyCollection<Guid> mentions, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        try
        {
            var sent = await sp.GetRequiredService<PostTeamMessageHandler>()
                .HandleAsync(new PostTeamMessageCommand(new PlatformActorId(actorId), new TenantId(spaceId), text, Mentions: [.. mentions.Select(m => new PlatformActorId(m))]), cancellationToken).ConfigureAwait(false);
            return ConversationsResult<Guid>.Success(sent.Id);
        }
        catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Conversations.NotAParticipant)
        {
            return ConversationsResult<Guid>.NotFound();
        }
        catch (InvalidOperationException ex) when (DomainErrorLocalizer.IsDomainErrorCode(ex.Message))
        {
            return ConversationsResult<Guid>.Refused(ex.Message);
        }
    }

    public async Task<ConversationsResult<bool>> MarkReadAsync(Guid actorId, Guid spaceId, DateTimeOffset readUpTo, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        try
        {
            await sp.GetRequiredService<MarkTeamReadHandler>()
                .HandleAsync(new MarkTeamReadCommand(new PlatformActorId(actorId), new TenantId(spaceId), readUpTo), cancellationToken).ConfigureAwait(false);
            return ConversationsResult<bool>.Success(true);
        }
        catch (InvalidOperationException ex) when (ex.Message == DomainErrorCodes.Conversations.NotAParticipant)
        {
            return ConversationsResult<bool>.NotFound();
        }
    }

    private static async Task<TeamChatThread> ThreadAsync(IServiceProvider sp, Guid actorId, Guid spaceId, TeamThreadView view, CancellationToken cancellationToken)
    {
        var names = new ConversationsClient.NameBook(sp, cancellationToken);
        var space = new TenantId(spaceId);

        // A member reads as themselves, or — the owner and the administrators — as the space: the SAME visibility rules of a class as in any conversation, asked for THIS reader, never for the
        // author. One answer per distinct class; a class nobody may show is one label for every reason (INV-PRIV-003).
        var role = await sp.GetRequiredService<FlowOS.Modules.Conversations.Application.TeamAccess>().RoleAsync(new PlatformActorId(actorId), space, cancellationToken).ConfigureAwait(false);
        var readingAs = role == FlowOS.Modules.Conversations.Application.TeamRole.SpaceWriter ? ConversationParty.Space(space) : ConversationParty.Person(new PlatformActorId(actorId));
        var cards = new Dictionary<Guid, ClassCard?>();
        foreach (var classId in view.Messages.Where(m => m.Context is { Kind: ClassCardAccess.ClassKind }).Select(m => m.Context!.Value.Id).Distinct())
            cards[classId] = await ClassCardAccess.ResolveForReaderAsync(sp, new PlatformActorId(actorId), readingAs, classId, cancellationToken).ConfigureAwait(false);

        var messages = new List<TeamChatMessage>();
        // The page arrives newest first; the stream reads oldest first.
        foreach (var m in view.Messages.Reverse())
            messages.Add(new TeamChatMessage(
                m.Id, m.Author, m.IsRedacted ? null : await names.PersonAsync(new PlatformActorId(m.Author)).ConfigureAwait(false),
                m.Author == actorId, m.OnBehalfOfSpace, m.Text, m.IsRedacted, m.SentAt,
                m.Context is { } context
                    ? new MessageCard(context.Kind, context.Kind == ClassCardAccess.ClassKind && cards.TryGetValue(context.Id, out var card) ? card : null)
                    : null,
                m.IsRedacted ? null : m.Mentions));

        var spaceWriters = (await sp.GetRequiredService<ISpaceAuthority>().GetOwnersAndAdminsAsync(space, cancellationToken).ConfigureAwait(false)).Distinct().ToList();
        var members = new List<PlatformActorId>(spaceWriters);
        foreach (var source in sp.GetServices<ISpaceTeamMembers>())
            members.AddRange(await source.GetLeadersAsync(space, cancellationToken).ConfigureAwait(false));
        members = [.. members.Distinct()];

        // Who «@» offers: the members, by the name the chat shows for each, with the photo; one read for the photos.
        var faces = members.Count == 0
            ? new Dictionary<Guid, string>()
            : await sp.GetRequiredService<FlowOS.Web.Profile.IPersonAvatarClient>().GetManyAsync(members, cancellationToken).ConfigureAwait(false);
        var team = new List<TeamChatMember>();
        foreach (var member in members)
            team.Add(new TeamChatMember(
                member.Value, await names.PersonAsync(member).ConfigureAwait(false), spaceWriters.Contains(member),
                faces.TryGetValue(member.Value, out var face) && !string.IsNullOrEmpty(face) ? face : null));

        var shown = new List<string>();
        foreach (var member in members.Take(MemberNamesShown))
            if (await names.PersonAsync(member).ConfigureAwait(false) is { } full)
                shown.Add(full.Split(' ', StringSplitOptions.RemoveEmptyEntries)[0]);

        var hasOlder = view.Messages.Count == PageSize;
        var oldest = view.Messages.Count == 0 ? null : view.Messages[^1];
        return new TeamChatThread(
            view.ChatId?.Value, spaceId, await names.SpaceAsync(space).ConfigureAwait(false),
            await names.FaceAsync(ConversationParty.Space(space)).ConfigureAwait(false),
            members.Count, shown, messages, hasOlder, hasOlder && oldest is not null ? EncodeCursor(oldest) : null, view.Unread, view.OthersReadUpTo,
            role == FlowOS.Modules.Conversations.Application.TeamRole.SpaceWriter, team);
    }

    private static string EncodeCursor(TeamMessageView oldest) => $"{oldest.SentAt.UtcTicks:x}.{oldest.Id:N}";

    private static MessageCursor? DecodeCursor(string? token)
    {
        if (string.IsNullOrEmpty(token))
            return null;

        var parts = token.Split('.', 2);
        return parts.Length == 2
            && long.TryParse(parts[0], System.Globalization.NumberStyles.HexNumber, null, out var ticks)
            && ticks >= 0 && ticks <= DateTimeOffset.MaxValue.Ticks
            && Guid.TryParseExact(parts[1], "N", out var id)
                ? new MessageCursor(new DateTimeOffset(ticks, TimeSpan.Zero), new MessageId(id))
                : null;
    }
}
