// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using System.Net.Http.Json;
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using FlowOS.Web.Conversations;
using FlowOS.Web.FirstParty;

namespace FlowOS.ClientHttp;

// IConversationsClient over /api/me/conversations and /api/me/support (#13892). Who reads and writes is the token's person, as themselves, and the space of their list is the server's to know: neither is sent.
// A photo is the key of a file of the server, and the page that shows it here is not the server's, so its address is made whole.
public sealed class HttpConversationsClient(HttpClient http) : IConversationsClient
{
    public async Task<ConversationsResult<IReadOnlyList<ConversationRow>>> ListAsync(Guid actorId, IReadOnlyCollection<Guid> spaceIds, CancellationToken cancellationToken)
    {
        using var response = await GetAsync("/api/me/conversations", cancellationToken).ConfigureAwait(false);
        var read = await ConversationAnswers.ReadAsync<IReadOnlyList<ConversationRow>>(response, cancellationToken).ConfigureAwait(false);
        return read.Value is { } rows ? read with { Value = [.. rows.Select(Whole)] } : read;
    }

    public async Task<ConversationsResult<int>> UnreadAsync(Guid actorId, IReadOnlyCollection<Guid> spaceIds, CancellationToken cancellationToken)
    {
        using var response = await GetAsync("/api/me/conversations/unread", cancellationToken).ConfigureAwait(false);
        var read = await ConversationAnswers.ReadAsync<Unread>(response, cancellationToken).ConfigureAwait(false);
        return new ConversationsResult<int>(read.Kind, read.Value?.Count ?? 0, read.Message);
    }

    public async Task<ConversationsResult<ConversationThread>> OpenAsync(
        Guid actorId, IReadOnlyCollection<Guid> spaceIds, Guid conversationId, string? olderThanToken, CancellationToken cancellationToken)
    {
        var before = olderThanToken is null ? string.Empty : $"?before={Uri.EscapeDataString(olderThanToken)}";
        using var response = await GetAsync(Address(conversationId, before), cancellationToken).ConfigureAwait(false);
        var read = await ConversationAnswers.ReadAsync<ConversationThread>(response, cancellationToken).ConfigureAwait(false);
        return read.Value is { } thread ? read with { Value = thread with { Header = Whole(thread.Header) } } : read;
    }

    public async Task<ConversationsResult<IReadOnlyList<ChatSearchHit>>> SearchAsync(
        Guid actorId, IReadOnlyCollection<Guid> spaceIds, Guid conversationId, string? text, CancellationToken cancellationToken)
    {
        using var response = await PostAsync(Address(conversationId, "/search"), new { text }, cancellationToken).ConfigureAwait(false);
        return await ConversationAnswers.ReadAsync<IReadOnlyList<ChatSearchHit>>(response, cancellationToken).ConfigureAwait(false);
    }

    public async Task<ConversationsResult<Guid>> SendAsync(
        Guid actorId, Guid? actingForSpaceId, Guid conversationId, string? text, ConversationContextRef? context, CancellationToken cancellationToken)
    {
        if (actingForSpaceId is not null || context is not null)
            return await NoRoute<ConversationsResult<Guid>>().ConfigureAwait(false);

        using var response = await PostAsync(Address(conversationId, "/messages"), new { text }, cancellationToken).ConfigureAwait(false);
        return await ConversationAnswers.ReadIdAsync(response, cancellationToken).ConfigureAwait(false);
    }

    // The server finds the side the person is on, so the row of a space's conversation is marked the same way.
    public async Task<ConversationsResult<bool>> MarkReadAsync(Guid actorId, Guid? actingForSpaceId, Guid conversationId, DateTimeOffset readUpTo, CancellationToken cancellationToken)
    {
        using var response = await PostAsync(Address(conversationId, "/read"), new { upTo = readUpTo }, cancellationToken).ConfigureAwait(false);
        return await ConversationAnswers.ReadDoneAsync(response, cancellationToken).ConfigureAwait(false);
    }

    public async Task<ConversationsResult<bool>> SetBlockedAsync(Guid actorId, Guid? actingForSpaceId, Guid conversationId, bool blocked, CancellationToken cancellationToken)
    {
        if (actingForSpaceId is not null)
            return await NoRoute<ConversationsResult<bool>>().ConfigureAwait(false);

        using var request = new HttpRequestMessage(blocked ? HttpMethod.Put : HttpMethod.Delete, Address(conversationId, "/block"));
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        return await ConversationAnswers.ReadDoneAsync(response, cancellationToken).ConfigureAwait(false);
    }

    public async Task<ConversationsResult<Guid>> ReportAsync(
        Guid actorId, Guid? actingForSpaceId, Guid conversationId, Guid? messageId, MessageReportReason reason, string? details, CancellationToken cancellationToken)
    {
        if (actingForSpaceId is not null)
            return await NoRoute<ConversationsResult<Guid>>().ConfigureAwait(false);

        using var request = new HttpRequestMessage(HttpMethod.Post, Address(conversationId, "/reports"))
        {
            Content = JsonContent.Create(new { messageId, reason, details }, options: FirstPartyJson.Options),
        };
        request.Headers.AcceptLanguage.ParseAdd(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        return await ConversationAnswers.ReadIdAsync(response, cancellationToken).ConfigureAwait(false);
    }

    public async Task<ConversationsResult<NewConversationView>> PrepareNewSupportAsync(Guid actorId, Guid? actingForSpaceId, CancellationToken cancellationToken)
    {
        if (actingForSpaceId is not null)
            return await NoRoute<ConversationsResult<NewConversationView>>().ConfigureAwait(false);

        using var response = await GetAsync("/api/me/support", cancellationToken).ConfigureAwait(false);
        return await ConversationAnswers.ReadAsync<NewConversationView>(response, cancellationToken).ConfigureAwait(false);
    }

    public async Task<ConversationsResult<Guid>> SendToSupportAsync(Guid actorId, Guid? actingForSpaceId, string? text, CancellationToken cancellationToken)
    {
        if (actingForSpaceId is not null)
            return await NoRoute<ConversationsResult<Guid>>().ConfigureAwait(false);

        using var response = await PostAsync("/api/me/support/messages", new { text }, cancellationToken).ConfigureAwait(false);
        return await ConversationAnswers.ReadIdAsync(response, cancellationToken).ConfigureAwait(false);
    }

    // «Написати» (#13941): the person writes as themselves; writing for a space is the web's.
    public Task<ConversationsResult<NewConversationView>> PrepareNewAsync(Guid actorId, Guid? actingForSpaceId, Guid counterpartPersonId, CancellationToken cancellationToken) =>
        actingForSpaceId is null ? PrepareAsync($"/api/me/people/{counterpartPersonId}", cancellationToken) : NoRoute<ConversationsResult<NewConversationView>>();

    public Task<ConversationsResult<Guid>> StartAsync(Guid actorId, Guid? actingForSpaceId, Guid counterpartPersonId, string? text, CancellationToken cancellationToken) =>
        actingForSpaceId is null ? StartAsync($"/api/me/people/{counterpartPersonId}", text, cancellationToken) : NoRoute<ConversationsResult<Guid>>();

    public Task<ConversationsResult<NewConversationView>> PrepareNewWithSpaceAsync(Guid actorId, Guid counterpartSpaceId, CancellationToken cancellationToken) =>
        PrepareAsync($"/api/me/spaces/{counterpartSpaceId}", cancellationToken);

    public Task<ConversationsResult<Guid>> StartWithSpaceAsync(Guid actorId, Guid counterpartSpaceId, string? text, ConversationContextRef? context, CancellationToken cancellationToken) =>
        context is null ? StartAsync($"/api/me/spaces/{counterpartSpaceId}", text, cancellationToken) : NoRoute<ConversationsResult<Guid>>();

    // The people a space may write to are asked for by the picker, which the app does not draw.
    public Task<ConversationsResult<IReadOnlyList<NewChatCandidate>>> ListNewChatCandidatesAsync(Guid actorId, IReadOnlyCollection<Guid> spaceIds, CancellationToken cancellationToken) =>
        NoRoute<ConversationsResult<IReadOnlyList<NewChatCandidate>>>();

    private async Task<ConversationsResult<NewConversationView>> PrepareAsync(string counterpart, CancellationToken cancellationToken)
    {
        using var response = await GetAsync($"{counterpart}/conversation", cancellationToken).ConfigureAwait(false);
        var read = await ConversationAnswers.ReadAsync<NewConversationView>(response, cancellationToken).ConfigureAwait(false);
        return read.Value is { } view ? read with { Value = view with { CounterpartAvatarRef = Whole(view.CounterpartAvatarRef) } } : read;
    }

    private async Task<ConversationsResult<Guid>> StartAsync(string counterpart, string? text, CancellationToken cancellationToken)
    {
        using var response = await PostAsync($"{counterpart}/messages", new { text }, cancellationToken).ConfigureAwait(false);
        return await ConversationAnswers.ReadIdAsync(response, cancellationToken).ConfigureAwait(false);
    }

    private static string Address(Guid conversationId, string part = "") => $"/api/me/conversations/{conversationId}{part}";

    // The names of a deleted person and the like are written in the language of the reader.
    private async Task<HttpResponseMessage> GetAsync(string path, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, path);
        request.Headers.AcceptLanguage.ParseAdd(CultureInfo.CurrentUICulture.TwoLetterISOLanguageName);
        return await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
    }

    private Task<HttpResponseMessage> PostAsync(string path, object body, CancellationToken cancellationToken) => http.PostAsJsonAsync(path, body, FirstPartyJson.Options, cancellationToken);

    private ConversationRow Whole(ConversationRow row) =>
        row with { CounterpartAvatarRef = Whole(row.CounterpartAvatarRef) };

    private string? Whole(string? photo) =>
        photo is { Length: > 0 } && http.BaseAddress is { } host ? new Uri(host, $"/media/{photo}").AbsoluteUri : photo;

    private static Task<T> NoRoute<T>() => throw new NotSupportedException("The first-party API has no route for this part of the messages.");

    private sealed record Unread(int Count);
}
