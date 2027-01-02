// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.DeviceSessions;
using FlowOS.Web.Components;
using FlowOS.Web.Conversations;
using FlowOS.Web.DeveloperPlatform;
using FlowOS.Web.Shell;

namespace FlowOS.Web.FirstParty;

// «Повідомлення» of the shell (#13892). The person is the token's. They read and write as themselves; the list also has the conversations of their space and their team chats, because the web's list has them, and
// opening one of those answers `opens_on_web`. The space is the one a sign-in gives the person, never one the request names. A conversation of others is 404 to read, to answer and to mark.
internal static class FirstPartyConversationEndpoints
{
    public static void Map(WebApplication app)
    {
        app.MapGet("/api/me/conversations", ListAsync).AllowAnonymous();
        app.MapGet("/api/me/conversations/unread", CountUnreadAsync).AllowAnonymous();
        app.MapGet("/api/me/conversations/{id:guid}", OpenAsync).AllowAnonymous();
        app.MapPost("/api/me/conversations/{id:guid}/search", SearchAsync).AllowAnonymous().DisableAntiforgery();
        app.MapPost("/api/me/conversations/{id:guid}/messages", SendAsync).AllowAnonymous().DisableAntiforgery();
        app.MapPost("/api/me/conversations/{id:guid}/read", MarkReadAsync).AllowAnonymous().DisableAntiforgery();
        app.MapPut("/api/me/conversations/{id:guid}/block", BlockAsync).AllowAnonymous().DisableAntiforgery();
        app.MapDelete("/api/me/conversations/{id:guid}/block", UnblockAsync).AllowAnonymous().DisableAntiforgery();
        app.MapPost("/api/me/conversations/{id:guid}/reports", ReportAsync).AllowAnonymous().DisableAntiforgery();
        app.MapGet("/api/me/people/{personId:guid}/conversation", PrepareWithPersonAsync).AllowAnonymous();
        app.MapPost("/api/me/people/{personId:guid}/messages", SendToPersonAsync).AllowAnonymous().DisableAntiforgery();
        app.MapGet("/api/me/spaces/{spaceId:guid}/conversation", PrepareWithSpaceAsync).AllowAnonymous();
        app.MapPost("/api/me/spaces/{spaceId:guid}/messages", SendToSpaceAsync).AllowAnonymous().DisableAntiforgery();
        app.MapGet("/api/me/support", PrepareSupportAsync).AllowAnonymous();
        app.MapPost("/api/me/support/messages", SendToSupportAsync).AllowAnonymous().DisableAntiforgery();
        app.MapGet("/api/me/team-chats", ListTeamChatsAsync).AllowAnonymous();
        app.MapPost("/api/me/team-chats/{spaceId:guid}/read", MarkTeamChatReadAsync).AllowAnonymous().DisableAntiforgery();
        app.MapGet("/api/me/message-templates", ListTemplatesAsync).AllowAnonymous();
        app.MapPost("/api/me/message-templates", CreateTemplateAsync).AllowAnonymous().DisableAntiforgery();
        app.MapPut("/api/me/message-templates/{id:guid}", UpdateTemplateAsync).AllowAnonymous().DisableAntiforgery();
        app.MapDelete("/api/me/message-templates/{id:guid}", DeleteTemplateAsync).AllowAnonymous().DisableAntiforgery();
    }

    private static async Task<IResult> ListAsync(
        HttpContext http, ResolveFirstPartyCallerHandler callers, IConversationsClient conversations, IPersonPrincipalReader principals, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        FirstPartyApiEndpoints.SpeakAsAsked(http);
        return Answer(await conversations.ListAsync(caller.ActorId.Value, await SpacesOfAsync(principals, caller), http.RequestAborted));
    }

    private static async Task<IResult> CountUnreadAsync(
        HttpContext http, ResolveFirstPartyCallerHandler callers, IConversationsClient conversations, IPersonPrincipalReader principals, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        var unread = await conversations.UnreadAsync(caller.ActorId.Value, await SpacesOfAsync(principals, caller), http.RequestAborted);
        return Results.Json(new Dictionary<string, int> { ["count"] = unread.Value });
    }

    private static async Task<IResult> OpenAsync(
        Guid id, string? before, HttpContext http, ResolveFirstPartyCallerHandler callers, IConversationsClient conversations, ITeamChatClient teamChats, IPersonPrincipalReader principals,
        PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        FirstPartyApiEndpoints.SpeakAsAsked(http);
        var actor = caller.ActorId.Value;
        var thread = await conversations.OpenAsync(actor, await SpacesOfAsync(principals, caller), id, before, http.RequestAborted);
        // The client reads the spaces of a person from their account, so a space's conversation is found here too: the header says for whom it is led.
        if (thread is { Kind: ConversationsResultKind.Success, Value.Header.ActingForSpaceId: not null }
            || (thread.Kind == ConversationsResultKind.NotFound && await teamChats.IsMemberOfChatAsync(actor, id, http.RequestAborted)))
            return FirstPartyApiEndpoints.Refused(ConversationOpensOnWeb.Error, StatusCodes.Status409Conflict);

        return Answer(thread);
    }

    // The words looked for travel in the body: an address is kept in logs, and what a person looks for in their messages is not for them.
    private static async Task<IResult> SearchAsync(
        Guid id, HttpContext http, ResolveFirstPartyCallerHandler callers, IConversationsClient conversations, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        return await FirstPartyApiEndpoints.BodyAsync<TextRequest>(http) is { } asked
            ? Answer(await conversations.SearchAsync(caller.ActorId.Value, [], id, asked.Text, http.RequestAborted))
            : InvalidRequest();
    }

    private static async Task<IResult> SendAsync(
        Guid id, HttpContext http, ResolveFirstPartyCallerHandler callers, IConversationsClient conversations, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        return await FirstPartyApiEndpoints.BodyAsync<TextRequest>(http) is { } message
            ? AnswerId(await conversations.SendAsync(caller.ActorId.Value, null, id, message.Text, null, http.RequestAborted))
            : InvalidRequest();
    }

    // The row of a space's conversation is marked from the list too. The list has every space of the person's account and the sign-in names one, so the side is the one the conversation opens for.
    private static async Task<IResult> MarkReadAsync(
        Guid id, HttpContext http, ResolveFirstPartyCallerHandler callers, IConversationsClient conversations, IPersonPrincipalReader principals, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;
        if (await FirstPartyApiEndpoints.BodyAsync<ReadRequest>(http) is not { UpTo: { } upTo })
            return InvalidRequest();

        var actor = caller.ActorId.Value;
        var thread = await conversations.OpenAsync(actor, await SpacesOfAsync(principals, caller), id, null, http.RequestAborted);
        if (thread is not { Kind: ConversationsResultKind.Success, Value: { } opened })
            return Answer(thread);

        return AnswerNothing(await conversations.MarkReadAsync(actor, opened.Header.ActingForSpaceId, id, upTo, http.RequestAborted));
    }

    private static Task<IResult> BlockAsync(
        Guid id, HttpContext http, ResolveFirstPartyCallerHandler callers, IConversationsClient conversations, PublicApiLimits ipLimits, FirstPartyLimits limits) =>
        SetBlockedAsync(id, true, http, callers, conversations, ipLimits, limits);

    private static Task<IResult> UnblockAsync(
        Guid id, HttpContext http, ResolveFirstPartyCallerHandler callers, IConversationsClient conversations, PublicApiLimits ipLimits, FirstPartyLimits limits) =>
        SetBlockedAsync(id, false, http, callers, conversations, ipLimits, limits);

    // As themselves (#14135): a space's conversation opens on the web, and so does its block.
    private static async Task<IResult> SetBlockedAsync(
        Guid id, bool blocked, HttpContext http, ResolveFirstPartyCallerHandler callers, IConversationsClient conversations, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        return caller is null ? refusal! : AnswerNothing(await conversations.SetBlockedAsync(caller.ActorId.Value, null, id, blocked, http.RequestAborted));
    }

    // The words of the complaint are written into the person's conversation with support, in their language.
    private static async Task<IResult> ReportAsync(
        Guid id, HttpContext http, ResolveFirstPartyCallerHandler callers, IConversationsClient conversations, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;
        if (await FirstPartyApiEndpoints.BodyAsync<ReportRequest>(http) is not { Reason: { } reason } report)
            return InvalidRequest();

        FirstPartyApiEndpoints.SpeakAsAsked(http);
        return AnswerId(await conversations.ReportAsync(caller.ActorId.Value, null, id, report.MessageId, reason, report.Details, http.RequestAborted));
    }

    // «Написати» (#13941): as themselves, never for a space. Someone the person has no basis to write to answers as one that does not exist.
    private static async Task<IResult> PrepareWithPersonAsync(
        Guid personId, HttpContext http, ResolveFirstPartyCallerHandler callers, IConversationsClient conversations, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        FirstPartyApiEndpoints.SpeakAsAsked(http);
        return Answer(await conversations.PrepareNewAsync(caller.ActorId.Value, null, personId, http.RequestAborted));
    }

    private static async Task<IResult> SendToPersonAsync(
        Guid personId, HttpContext http, ResolveFirstPartyCallerHandler callers, IConversationsClient conversations, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        return await FirstPartyApiEndpoints.BodyAsync<TextRequest>(http) is { } message
            ? AnswerId(await conversations.StartAsync(caller.ActorId.Value, null, personId, message.Text, http.RequestAborted))
            : InvalidRequest();
    }

    private static async Task<IResult> PrepareWithSpaceAsync(
        Guid spaceId, HttpContext http, ResolveFirstPartyCallerHandler callers, IConversationsClient conversations, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        FirstPartyApiEndpoints.SpeakAsAsked(http);
        return Answer(await conversations.PrepareNewWithSpaceAsync(caller.ActorId.Value, spaceId, http.RequestAborted));
    }

    private static async Task<IResult> SendToSpaceAsync(
        Guid spaceId, HttpContext http, ResolveFirstPartyCallerHandler callers, IConversationsClient conversations, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        return await FirstPartyApiEndpoints.BodyAsync<TextRequest>(http) is { } message
            ? AnswerId(await conversations.StartWithSpaceAsync(caller.ActorId.Value, spaceId, message.Text, null, http.RequestAborted))
            : InvalidRequest();
    }

    private static async Task<IResult> PrepareSupportAsync(
        HttpContext http, ResolveFirstPartyCallerHandler callers, IConversationsClient conversations, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        return caller is null ? refusal! : Answer(await conversations.PrepareNewSupportAsync(caller.ActorId.Value, null, http.RequestAborted));
    }

    private static async Task<IResult> SendToSupportAsync(
        HttpContext http, ResolveFirstPartyCallerHandler callers, IConversationsClient conversations, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        return await FirstPartyApiEndpoints.BodyAsync<TextRequest>(http) is { } message
            ? AnswerId(await conversations.SendToSupportAsync(caller.ActorId.Value, null, message.Text, http.RequestAborted))
            : InvalidRequest();
    }

    private static async Task<IResult> ListTeamChatsAsync(
        HttpContext http, ResolveFirstPartyCallerHandler callers, ITeamChatClient teamChats, IPersonPrincipalReader principals, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        return caller is null ? refusal! : Answer(await teamChats.ListAsync(caller.ActorId.Value, await SpacesOfAsync(principals, caller), http.RequestAborted));
    }

    // Membership is the handler's to decide: a space the person is not in answers as one that does not exist.
    private static async Task<IResult> MarkTeamChatReadAsync(
        Guid spaceId, HttpContext http, ResolveFirstPartyCallerHandler callers, ITeamChatClient teamChats, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        return await FirstPartyApiEndpoints.BodyAsync<ReadRequest>(http) is { UpTo: { } upTo }
            ? AnswerNothing(await teamChats.MarkReadAsync(caller.ActorId.Value, spaceId, upTo, http.RequestAborted))
            : InvalidRequest();
    }

    private static async Task<IResult> ListTemplatesAsync(
        HttpContext http, ResolveFirstPartyCallerHandler callers, IUserTemplatesClient templates, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        return caller is null ? refusal! : Answer(await templates.ListAsync(caller.ActorId.Value, null, http.RequestAborted));
    }

    private static async Task<IResult> CreateTemplateAsync(
        HttpContext http, ResolveFirstPartyCallerHandler callers, IUserTemplatesClient templates, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        return await FirstPartyApiEndpoints.BodyAsync<TemplateRequest>(http) is { } template
            ? AnswerId(await templates.CreateAsync(caller.ActorId.Value, null, template.Title, template.Body, http.RequestAborted))
            : InvalidRequest();
    }

    private static async Task<IResult> UpdateTemplateAsync(
        Guid id, HttpContext http, ResolveFirstPartyCallerHandler callers, IUserTemplatesClient templates, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        if (caller is null)
            return refusal!;

        return await FirstPartyApiEndpoints.BodyAsync<TemplateRequest>(http) is { } template
            ? AnswerNothing(await templates.UpdateAsync(caller.ActorId.Value, null, id, template.Title, template.Body, http.RequestAborted))
            : InvalidRequest();
    }

    private static async Task<IResult> DeleteTemplateAsync(
        Guid id, HttpContext http, ResolveFirstPartyCallerHandler callers, IUserTemplatesClient templates, PublicApiLimits ipLimits, FirstPartyLimits limits)
    {
        var (caller, refusal) = await FirstPartyApiEndpoints.AuthorizeAsync(http, callers, ipLimits, limits);
        return caller is null ? refusal! : AnswerNothing(await templates.DeleteAsync(caller.ActorId.Value, null, id, http.RequestAborted));
    }

    // Only a candidate: every client asks the authority whether the person may act for it.
    private static async Task<IReadOnlyCollection<Guid>> SpacesOfAsync(IPersonPrincipalReader principals, FirstPartyCaller caller) =>
        Guid.TryParse((await principals.ReadAsync(caller.ActorId))?.FindFirst(FlowClaimTypes.TenantIdSnakeCase)?.Value, out var space) ? [space] : [];

    private static IResult Answer<T>(ConversationsResult<T> result) => Answer(result, () => Results.Json(result.Value, FirstPartyJson.Options));

    private static IResult AnswerId(ConversationsResult<Guid> result) => Answer(result, () => Results.Json(new Dictionary<string, Guid> { ["id"] = result.Value }));

    private static IResult AnswerNothing(ConversationsResult<bool> result) => Answer(result, Results.NoContent);

    // A refusal of the domain goes out as its own code: the app has the words for it.
    private static IResult Answer<T>(ConversationsResult<T> result, Func<IResult> success) => result.Kind switch
    {
        ConversationsResultKind.Success => success(),
        ConversationsResultKind.Refused => FirstPartyApiEndpoints.Refused(result.Message!, StatusCodes.Status409Conflict),
        _ => FirstPartyApiEndpoints.Refused("not_found", StatusCodes.Status404NotFound),
    };

    private static IResult InvalidRequest() => FirstPartyApiEndpoints.Refused("invalid_request", StatusCodes.Status400BadRequest);

    private sealed record TextRequest(string? Text);

    private sealed record ReportRequest(Guid? MessageId, MessageReportReason? Reason, string? Details);

    private sealed record ReadRequest(DateTimeOffset? UpTo);

    private sealed record TemplateRequest(string? Title, string? Body);
}
