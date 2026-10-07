// SPDX-License-Identifier: Apache-2.0
using System.Net;
using FlowOS.Modules.Messenger.Application;
using FlowOS.Modules.Messenger.Application.Ports;
using FlowOS.Modules.Messenger.Application.Registry;
using FlowOS.Modules.Messenger.Domain.Entities;
using FlowOS.Modules.Messenger.Domain.ValueObjects;
using FlowOS.Modules.Messenger.Infrastructure;
using Microsoft.Extensions.Options;
using Xunit;

namespace FlowOS.Tests.Unit.Messenger.Infrastructure;

// #7121 / DEC-167 — the sender for the FlowOS-operated platform Page: no tenant, token from configuration.
public sealed class MetaGraphPlatformMessengerSenderTests
{
    private static readonly MetaPageId FacebookPage = new("fb-platform");

    private sealed class Templates : IMessengerTemplateRegistry
    {
        public MessengerTemplate? Resolve(string templateKey, string locale, IReadOnlyDictionary<string, string>? parameters = null) =>
            templateKey == "booking_confirmed"
                ? new MessengerTemplate("Your booking is confirmed!", MessengerMessageTags.ConfirmedEventUpdate)
                : null;
    }

    private static PlatformMessengerOptions Configured() => new()
    {
        FacebookPageId = "fb-platform",
        InstagramAccountId = "ig-platform",
        InstagramUsername = "flowos.in.ua",
        PageAccessToken = " platform-token ",
    };

    private static MetaGraphPlatformMessengerSender Make(StubHttpMessageHandler handler, PlatformMessengerOptions? options = null) =>
        new(new HttpClient(handler), new Templates(), options ?? Configured(),
            Options.Create(new MetaAppOptions { GraphApiBaseUrl = "https://graph.example.test/v19.0" }));

    private static Task<MessengerSendResult> Send(
        MetaGraphPlatformMessengerSender sender, MetaPageId? page = null, MessengerSurface surface = MessengerSurface.Facebook,
        string template = "booking_confirmed", bool within = true) =>
        sender.SendAsync("psid-1", page ?? FacebookPage, surface, template, "uk", within, CancellationToken.None);

    [Fact]
    public async Task Send_PostsToThePlatformPage_WithTheConfiguredTrimmedToken()
    {
        var handler = StubHttpMessageHandler.Returning(HttpStatusCode.OK, """{"recipient_id":"psid-1","message_id":"mid.1"}""");

        var result = await Send(Make(handler));

        Assert.True(result.Success);
        Assert.Equal("mid.1", result.ProviderMessageId);
        var request = Assert.Single(handler.Requests);
        Assert.Equal("https://graph.example.test/v19.0/fb-platform/messages", request.RequestUri!.ToString());
        Assert.Equal("platform-token", request.Headers.Authorization!.Parameter);
    }

    // The request (and its content) is disposed by the sender, so the body is captured inside the stub.
    private static StubHttpMessageHandler Capturing(List<string> bodies) => new(request =>
    {
        bodies.Add(request.Content!.ReadAsStringAsync().Result);
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"message_id":"mid.1"}""") };
    });

    [Fact]
    public async Task Send_InsideTheWindow_UsesResponse_AndOutsideItAMessageTag()
    {
        var bodies = new List<string>();

        await Send(Make(Capturing(bodies)), within: true);
        await Send(Make(Capturing(bodies)), within: false);

        Assert.Contains("\"RESPONSE\"", bodies[0]);
        Assert.DoesNotContain("\"tag\"", bodies[0]);
        Assert.Contains("\"MESSAGE_TAG\"", bodies[1]);
        Assert.Contains(MessengerMessageTags.ConfirmedEventUpdate, bodies[1]);
    }

    [Fact]
    public async Task Send_ForAnUnconfiguredSurface_DoesNotCallMeta()
    {
        var handler = StubHttpMessageHandler.Returning(HttpStatusCode.OK, """{"message_id":"mid.1"}""");
        var options = Configured();
        options.PageAccessToken = null;

        var result = await Send(Make(handler, options));

        Assert.Equal(MessengerSendFailureReason.PageNotConnected, result.FailureReason);
        Assert.Empty(handler.Requests);
    }

    // A PSID is valid on one Page only: a binding made against another account must not carry this token to it.
    [Fact]
    public async Task Send_ForABindingMadeAgainstAnotherPage_DoesNotCallMeta()
    {
        var handler = StubHttpMessageHandler.Returning(HttpStatusCode.OK, """{"message_id":"mid.1"}""");

        var result = await Send(Make(handler), page: new MetaPageId("the-old-page"));

        Assert.Equal(MessengerSendFailureReason.PageNotConnected, result.FailureReason);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task Send_Instagram_PostsToTheInstagramAccount()
    {
        var handler = StubHttpMessageHandler.Returning(HttpStatusCode.OK, """{"message_id":"mid.1"}""");

        await Send(Make(handler), page: new MetaPageId("ig-platform"), surface: MessengerSurface.Instagram);

        Assert.Equal("https://graph.example.test/v19.0/ig-platform/messages", handler.Requests.Single().RequestUri!.ToString());
    }

    [Fact]
    public async Task Send_AnUnknownTemplate_IsRefusedBeforeAnyCall()
    {
        var handler = StubHttpMessageHandler.Returning(HttpStatusCode.OK, """{"message_id":"mid.1"}""");

        var result = await Send(Make(handler), template: "nope");

        Assert.Equal(MessengerSendFailureReason.TemplateNotApproved, result.FailureReason);
        Assert.Empty(handler.Requests);
    }

    // ── the recipient-level failures (#7121) ─────────────────────────────────────────────────────────

    [Theory]
    [InlineData("""{"error":{"message":"This person isn't available right now","code":551}}""")]
    [InlineData("""{"error":{"message":"No matching user found","code":100,"error_subcode":2018001}}""")]
    public async Task Send_ARecipientWhoCannotBeReached_IsRecipientUnreachable_NotAProviderError(string body)
    {
        var result = await Send(Make(StubHttpMessageHandler.Returning(HttpStatusCode.BadRequest, body)));

        Assert.Equal(MessengerSendFailureReason.RecipientUnreachable, result.FailureReason);
        Assert.Null(result.ProviderErrorCode);
    }

    // Code 100 alone is a malformed request, not a dead recipient.
    [Fact]
    public async Task Send_Code100WithoutTheNoMatchingUserSubcode_IsAProviderError()
    {
        var result = await Send(Make(StubHttpMessageHandler.Returning(
            HttpStatusCode.BadRequest, """{"error":{"message":"Invalid parameter","code":100}}""")));

        Assert.Equal(MessengerSendFailureReason.ProviderError, result.FailureReason);
    }

    [Fact]
    public async Task Send_ARateLimit_StaysAProviderError_ClassifiedMeta429()
    {
        var result = await Send(Make(StubHttpMessageHandler.Returning(
            HttpStatusCode.TooManyRequests, """{"error":{"message":"slow down","code":4}}""")));

        Assert.Equal(MessengerSendFailureReason.ProviderError, result.FailureReason);
        Assert.Equal("meta_429", result.ProviderErrorCode);
    }

    [Fact]
    public async Task Send_OutsideTheWindow_IsOutsideWindow()
    {
        var result = await Send(Make(StubHttpMessageHandler.Returning(
            HttpStatusCode.BadRequest, """{"error":{"message":"outside window","code":10}}""")), within: false);

        Assert.Equal(MessengerSendFailureReason.OutsideWindow, result.FailureReason);
    }

    // A proxy can answer 200 with a body that is not an object.
    [Theory]
    [InlineData("[]")]
    [InlineData("null")]
    public async Task Send_ABodyThatIsNotAJsonObject_IsAProviderError_NotACrash(string body)
    {
        var result = await Send(Make(StubHttpMessageHandler.Returning(HttpStatusCode.OK, body)));

        Assert.Equal(MessengerSendFailureReason.ProviderError, result.FailureReason);
    }

    // Host shutdown is not a Meta fault: it must propagate, not read as a provider error.
    [Fact]
    public async Task Send_WhenTheCallersTokenIsCancelled_Propagates()
    {
        using var cts = new CancellationTokenSource();
        var handler = new StubHttpMessageHandler(_ =>
        {
            cts.Cancel();
            throw new TaskCanceledException();
        });

        await Assert.ThrowsAsync<TaskCanceledException>(() =>
            Make(handler).SendAsync("psid-1", FacebookPage, MessengerSurface.Facebook, "booking_confirmed", "uk", true, cts.Token));
    }
}
