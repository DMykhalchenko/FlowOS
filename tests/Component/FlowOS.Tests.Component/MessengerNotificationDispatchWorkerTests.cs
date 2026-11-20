using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Application.Queries;
using FlowOS.Modules.CRM.Domain.Aggregates;
using FlowOS.Modules.CRM.Domain.ValueObjects;
using FlowOS.Modules.Messenger.Application;
using FlowOS.Modules.Messenger.Application.Commands;
using FlowOS.Modules.Messenger.Application.Ports;
using FlowOS.Modules.Messenger.Application.Queries;
using FlowOS.Modules.Messenger.Application.Registry;
using FlowOS.Modules.Messenger.Domain.Entities;
using FlowOS.Modules.Messenger.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Web.Notifications;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Component;

// #3710: MessengerNotificationDispatchWorker.ProcessOneAsync per-item branching — recipient resolution,
// the tenant page-connection gate, the 24h messaging-window pre-check, and provider-outcome mapping.
public sealed class MessengerNotificationDispatchWorkerTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly MetaPageId Page = new("page-1");
    private const string Psid = "psid-1";

    private static NotificationRequest MakeRequest(string recipientRef, string templateKey = "booking.confirmed") =>
        NotificationRequest.Create(Tenant, NotificationChannel.Messenger, templateKey, recipientRef, $"corr-{Guid.NewGuid():N}", true, false);

    private static Client MakeClient() =>
        Client.CreateLinked(Tenant, new PlatformActorId(Guid.NewGuid()), $"{Guid.NewGuid():N}@example.com");

    private static MessengerIdentityBinding MakeBinding(PlatformActorId actor, bool insideWindow) =>
        MakeBinding(actor, insideWindow, MessengerSurface.Facebook);

    private static MessengerIdentityBinding MakeBinding(PlatformActorId actor, bool insideWindow, MessengerSurface surface)
    {
        var binding = MessengerIdentityBinding.CreateActive(Tenant, Page, Psid, surface, actor, "Person", "uk");
        // LastMessageAtUtc is null on a fresh binding — that IS the outside-the-window case (the person has
        // never written to the Page). UpdateLastMessageSeen stamps UtcNow, i.e. squarely inside it.
        if (insideWindow) binding.UpdateLastMessageSeen();
        return binding;
    }

    private static MessengerPageConnection MakeConnection(MessengerSurface surface = MessengerSurface.Facebook) =>
        MessengerPageConnection.Connect(Tenant, Page, surface, "encrypted-token", DateTimeOffset.UtcNow);

    private static async Task<(bool Outcome, NotificationRequest Notification)> RunAsync(
        NotificationRequest notification,
        MessengerIdentityBinding? binding,
        MessengerPageConnection? connection,
        MessengerTemplate? template,
        Client? client,
        MessengerSendResult sendResult)
    {
        var notifications = new FakeNotificationRepository();
        await notifications.TryAddAsync(notification, CancellationToken.None);
        var pages = connection is null ? new FakePageConnectionRepository() : new FakePageConnectionRepository(connection);

        var outcome = await MessengerNotificationDispatchWorker.ProcessOneAsync(
            notification,
            new FakeBindingRepository(binding),
            pages,
            new FakeTemplateRegistry(template),
            new FakeClientRepository(client),
            new FakeMessengerSender(sendResult),
            new MarkNotificationSentHandler(notifications),
            new MarkNotificationFailedHandler(notifications),
            new MarkNotificationUndeliverableHandler(notifications),
            new MarkMessengerPageDegradedHandler(pages),
            new MarkMessengerPageHealthyHandler(pages),
            platform: null,
            NullLogger.Instance,
            CancellationToken.None);

        return (outcome, notification);
    }

    private static readonly MessengerTemplate TaggedTemplate =
        new("Ваше заняття підтверджено.", MessengerMessageTags.ConfirmedEventUpdate);

    // DEC-366 — the studio's own Pages and bindings need a studio; the platform bot is the only Messenger path for a person without one. With no
    // platform bot wired (`platform: null` here) a request with no studio has nowhere to go: Undeliverable, never a throw on the missing tenant. The
    // binding below belongs to a studio and is deliberately present, so the answer is the missing studio and not an absent binding.
    [Fact]
    public async Task ProcessOneAsync_ARequestWithNoStudio_IsUndeliverable_AndTheStudiosPageIsNotConsulted()
    {
        var actor = new PlatformActorId(Guid.NewGuid());
        var notification = NotificationRequest.Create(
            null, NotificationChannel.Messenger, "booking.confirmed", $"actor:{actor.Value}", "corr-studio-less", true, false);

        var (outcome, stored) = await RunAsync(
            notification, MakeBinding(actor, insideWindow: true), MakeConnection(), TaggedTemplate, client: null,
            MessengerSendResult.Sent("provider-msg-1"));

        Assert.False(outcome);
        Assert.Equal(NotificationDeliveryStatus.Undeliverable, stored.Status);
        Assert.Equal(DomainErrorCodes.Notification.RecipientHasNoAddress, stored.FailureCode);
        Assert.Null(stored.TenantIdOrNull);
    }

    [Fact]
    public async Task ProcessOneAsync_UnparseableRecipientRef_MarksFailedNotResolved()
    {
        var (outcome, notification) = await RunAsync(
            MakeRequest("not-a-typed-ref"), binding: null, MakeConnection(), TaggedTemplate, client: null,
            MessengerSendResult.Sent("ignored"));

        Assert.False(outcome);
        Assert.Equal(NotificationDeliveryStatus.Failed, notification.Status);
        Assert.Equal(DomainErrorCodes.Notification.RecipientNotResolved, notification.FailureCode);
    }

    // #6412 — the person IS known; they simply have no active Messenger binding. Undeliverable, not
    // Failed: nothing will ever retry it and nothing could.
    [Fact]
    public async Task ProcessOneAsync_NoActiveBinding_MarksUndeliverable()
    {
        var client = MakeClient();
        var (outcome, notification) = await RunAsync(
            MakeRequest($"client:{client.Id.Value}"), binding: null, MakeConnection(), TaggedTemplate, client,
            MessengerSendResult.Sent("ignored"));

        Assert.False(outcome);
        Assert.Equal(NotificationDeliveryStatus.Undeliverable, notification.Status);
        Assert.Equal(DomainErrorCodes.Notification.RecipientHasNoAddress, notification.FailureCode);
        Assert.False(notification.WillRetry);
    }

    // A revoked binding is not a deliverable one, and FindAllForActorAsync does not filter by status.
    // #6412 — same "no active binding" shape as above, so this is Undeliverable too.
    [Fact]
    public async Task ProcessOneAsync_RevokedBinding_MarksUndeliverable()
    {
        var client = MakeClient();
        var binding = MakeBinding(client.LinkedActorId!.Value, insideWindow: true);
        binding.Revoke("person disconnected");

        var (outcome, notification) = await RunAsync(
            MakeRequest($"client:{client.Id.Value}"), binding, MakeConnection(), TaggedTemplate, client,
            MessengerSendResult.Sent("ignored"));

        Assert.False(outcome);
        Assert.Equal(NotificationDeliveryStatus.Undeliverable, notification.Status);
        Assert.Equal(DomainErrorCodes.Notification.RecipientHasNoAddress, notification.FailureCode);
    }

    // AC2 — `actor:` is the form a teacher or host is addressed by; they hold no CRM client at all.
    [Fact]
    public async Task ProcessOneAsync_ActorRecipientRef_ResolvesAndSends()
    {
        var actor = new PlatformActorId(Guid.NewGuid());
        var (outcome, notification) = await RunAsync(
            MakeRequest($"actor:{actor.Value}"), MakeBinding(actor, insideWindow: true), MakeConnection(),
            TaggedTemplate, client: null, MessengerSendResult.Sent("provider-msg-actor"));

        Assert.True(outcome);
        Assert.Equal(NotificationDeliveryStatus.Sent, notification.Status);
        Assert.Equal("provider-msg-actor", notification.ProviderMessageId);
    }

    // AC2 + AC5 — `client:` resolves THROUGH the CRM row to the person behind it.
    [Fact]
    public async Task ProcessOneAsync_ClientRecipientRef_SendSucceeds_MarksSentWithProviderMessageId()
    {
        var client = MakeClient();
        var (outcome, notification) = await RunAsync(
            MakeRequest($"client:{client.Id.Value}"), MakeBinding(client.LinkedActorId!.Value, insideWindow: true),
            MakeConnection(), TaggedTemplate, client, MessengerSendResult.Sent("provider-msg-1"));

        Assert.True(outcome);
        Assert.Equal(NotificationDeliveryStatus.Sent, notification.Status);
        Assert.Equal("provider-msg-1", notification.ProviderMessageId);
    }

    // AC3 — an honest, actionable failure code instead of a generic one.
    [Fact]
    public async Task ProcessOneAsync_TenantHasNoPageConnection_MarksFailedPageNotConnected()
    {
        var actor = new PlatformActorId(Guid.NewGuid());
        var (outcome, notification) = await RunAsync(
            MakeRequest($"actor:{actor.Value}"), MakeBinding(actor, insideWindow: true), connection: null,
            TaggedTemplate, client: null, MessengerSendResult.Sent("never-sent"));

        Assert.False(outcome);
        Assert.Equal(DomainErrorCodes.Messenger.PageNotConnected, notification.FailureCode);
    }

    [Fact]
    public async Task ProcessOneAsync_PageConnectionDisconnected_MarksFailedPageNotConnected()
    {
        var actor = new PlatformActorId(Guid.NewGuid());
        var connection = MakeConnection();
        connection.Disconnect(DateTimeOffset.UtcNow);

        var (outcome, notification) = await RunAsync(
            MakeRequest($"actor:{actor.Value}"), MakeBinding(actor, insideWindow: true), connection,
            TaggedTemplate, client: null, MessengerSendResult.Sent("never-sent"));

        Assert.False(outcome);
        Assert.Equal(DomainErrorCodes.Messenger.PageNotConnected, notification.FailureCode);
    }

    // AC4 — an unresolvable template is its own answer, not a generic delivery failure.
    [Fact]
    public async Task ProcessOneAsync_TemplateDoesNotResolve_MarksFailedTemplateNotApproved()
    {
        var actor = new PlatformActorId(Guid.NewGuid());
        var (outcome, notification) = await RunAsync(
            MakeRequest($"actor:{actor.Value}"), MakeBinding(actor, insideWindow: true), MakeConnection(),
            template: null, client: null, MessengerSendResult.Sent("never-sent"));

        Assert.False(outcome);
        Assert.Equal(DomainErrorCodes.Messenger.TemplateNotApproved, notification.FailureCode);
    }

    // #3863 — outside the window, a tag is the only thing that can carry the send, so a tag Meta does
    // not recognise is refused before the adapter is even called: it can only fail there.
    [Theory]
    [InlineData("NOT_A_REAL_TAG")]
    [InlineData("")]
    // Case-sensitive: Meta matches these exactly, so a lowercased tag must not pass the local check.
    [InlineData("account_update")]
    public async Task ProcessOneAsync_OutsideWindow_UnrecognisedMessageTag_MarksFailedTemplateNotApproved_WithoutCallingAdapter(string tag)
    {
        var actor = new PlatformActorId(Guid.NewGuid());
        var sender = new FakeMessengerSender(MessengerSendResult.Sent("must-not-be-called"));
        var notification = MakeRequest($"actor:{actor.Value}");
        var notifications = new FakeNotificationRepository();
        await notifications.TryAddAsync(notification, CancellationToken.None);
        var pages = new FakePageConnectionRepository(MakeConnection());

        var outcome = await MessengerNotificationDispatchWorker.ProcessOneAsync(
            notification,
            new FakeBindingRepository(MakeBinding(actor, insideWindow: false)),
            pages,
            new FakeTemplateRegistry(new MessengerTemplate("text", tag)),
            new FakeClientRepository(),
            sender,
            new MarkNotificationSentHandler(notifications),
            new MarkNotificationFailedHandler(notifications),
            new MarkNotificationUndeliverableHandler(notifications),
            new MarkMessengerPageDegradedHandler(pages),
            new MarkMessengerPageHealthyHandler(pages),
            platform: null,
            NullLogger.Instance,
            CancellationToken.None);

        Assert.False(outcome);
        Assert.Equal(DomainErrorCodes.Messenger.TemplateNotApproved, notification.FailureCode);
        Assert.Equal(0, sender.CallCount);
    }

    // #3863 — inside the window a standard RESPONSE send needs no tag at all, so an unrecognised (or
    // empty) configured tag must not block a person FlowOS can reach with a plain message.
    [Theory]
    [InlineData("NOT_A_REAL_TAG")]
    [InlineData("")]
    public async Task ProcessOneAsync_InsideWindow_UnrecognisedMessageTag_StillSends_WithoutRequiringTheTag(string tag)
    {
        var actor = new PlatformActorId(Guid.NewGuid());
        var sender = new FakeMessengerSender(MessengerSendResult.Sent("provider-msg-response"));
        var notification = MakeRequest($"actor:{actor.Value}");
        var notifications = new FakeNotificationRepository();
        await notifications.TryAddAsync(notification, CancellationToken.None);
        var pages = new FakePageConnectionRepository(MakeConnection());

        var outcome = await MessengerNotificationDispatchWorker.ProcessOneAsync(
            notification,
            new FakeBindingRepository(MakeBinding(actor, insideWindow: true)),
            pages,
            new FakeTemplateRegistry(new MessengerTemplate("text", tag)),
            new FakeClientRepository(),
            sender,
            new MarkNotificationSentHandler(notifications),
            new MarkNotificationFailedHandler(notifications),
            new MarkNotificationUndeliverableHandler(notifications),
            new MarkMessengerPageDegradedHandler(pages),
            new MarkMessengerPageHealthyHandler(pages),
            platform: null,
            NullLogger.Instance,
            CancellationToken.None);

        Assert.True(outcome);
        Assert.Equal(1, sender.CallCount);
        Assert.True(sender.LastIsWithinMessagingWindow);
    }

    // #3863 — the worker passes its own window decision through to the adapter so it can choose
    // RESPONSE vs MESSAGE_TAG.
    [Fact]
    public async Task ProcessOneAsync_OutsideWindow_PassesIsWithinMessagingWindowFalseToTheAdapter()
    {
        var actor = new PlatformActorId(Guid.NewGuid());
        var sender = new FakeMessengerSender(MessengerSendResult.Sent("provider-msg-tag"));
        var notification = MakeRequest($"actor:{actor.Value}");
        var notifications = new FakeNotificationRepository();
        await notifications.TryAddAsync(notification, CancellationToken.None);
        var pages = new FakePageConnectionRepository(MakeConnection());

        var outcome = await MessengerNotificationDispatchWorker.ProcessOneAsync(
            notification,
            new FakeBindingRepository(MakeBinding(actor, insideWindow: false)),
            pages,
            new FakeTemplateRegistry(TaggedTemplate),
            new FakeClientRepository(),
            sender,
            new MarkNotificationSentHandler(notifications),
            new MarkNotificationFailedHandler(notifications),
            new MarkNotificationUndeliverableHandler(notifications),
            new MarkMessengerPageDegradedHandler(pages),
            new MarkMessengerPageHealthyHandler(pages),
            platform: null,
            NullLogger.Instance,
            CancellationToken.None);

        Assert.True(outcome);
        Assert.False(sender.LastIsWithinMessagingWindow);
    }

    // A recognised tag carries the message across the window, so a person who has never written to the
    // Page (LastMessageAtUtc null — which is every binding until #3858's webhook lands) is still reachable.
    [Theory]
    [InlineData(MessengerMessageTags.ConfirmedEventUpdate)]
    [InlineData(MessengerMessageTags.PostPurchaseUpdate)]
    [InlineData(MessengerMessageTags.AccountUpdate)]
    [InlineData(MessengerMessageTags.HumanAgent)]
    public async Task ProcessOneAsync_RecognisedTag_SendsEvenWithNoRecordedInboundMessage(string tag)
    {
        var actor = new PlatformActorId(Guid.NewGuid());
        var (outcome, notification) = await RunAsync(
            MakeRequest($"actor:{actor.Value}"), MakeBinding(actor, insideWindow: false), MakeConnection(),
            new MessengerTemplate("text", tag), client: null, MessengerSendResult.Sent("provider-msg-tagged"));

        Assert.True(outcome);
        Assert.Equal(NotificationDeliveryStatus.Sent, notification.Status);
        Assert.Equal("provider-msg-tagged", notification.ProviderMessageId);
    }

    // Each provider reason keeps its own code. WillRetry follows the code (#10938): the due-query reads the flag (#3862),
    // so `false` is a finality it delivers — and only a closed messaging window is final on the first attempt; the others
    // can still be fixed (a Page connected, a template approved) inside the retry window.
    [Theory]
    [InlineData(MessengerSendFailureReason.OutsideWindow, DomainErrorCodes.Messenger.OutsideMessagingWindow, false)]
    [InlineData(MessengerSendFailureReason.PageNotConnected, DomainErrorCodes.Messenger.PageNotConnected, true)]
    [InlineData(MessengerSendFailureReason.TemplateNotApproved, DomainErrorCodes.Messenger.TemplateNotApproved, true)]
    [InlineData(MessengerSendFailureReason.ProviderError, DomainErrorCodes.Notification.DeliveryFailed, true)]
    public async Task ProcessOneAsync_AdapterFailure_MapsToItsOwnCode(
        MessengerSendFailureReason reason, string expectedCode, bool expectedWillRetry)
    {
        var actor = new PlatformActorId(Guid.NewGuid());
        var (outcome, notification) = await RunAsync(
            MakeRequest($"actor:{actor.Value}"), MakeBinding(actor, insideWindow: true), MakeConnection(),
            TaggedTemplate, client: null, MessengerSendResult.Failed(reason));

        Assert.False(outcome);
        Assert.Equal(NotificationDeliveryStatus.Failed, notification.Status);
        Assert.Equal(expectedCode, notification.FailureCode);
        Assert.Equal(expectedWillRetry, notification.WillRetry);
    }

    // #10938 — the control: a closed window on the LAST retry that the ceiling allows is still final, and a closed window is
    // not re-selected by the due-query afterwards (the row says Failed with no retry).
    [Fact]
    public async Task ProcessOneAsync_ClosedWindow_IsFinalOnTheFirstAttempt()
    {
        var actor = new PlatformActorId(Guid.NewGuid());
        var (_, notification) = await RunAsync(
            MakeRequest($"actor:{actor.Value}"), MakeBinding(actor, insideWindow: false), MakeConnection(),
            TaggedTemplate, client: null, MessengerSendResult.Failed(MessengerSendFailureReason.OutsideWindow));

        Assert.Equal(NotificationDeliveryStatus.Failed, notification.Status);
        Assert.Equal(DomainErrorCodes.Messenger.OutsideMessagingWindow, notification.FailureCode);
        Assert.False(notification.WillRetry);
        Assert.Equal(1, notification.RetryCount);
    }

    // #5024 — ProviderError is the one failure reason that means "the connection itself just misbehaved",
    // so it is the one that degrades the MessengerPageConnection; the adapter's classified code becomes
    // the studio-facing DegradeReason.
    [Fact]
    public async Task ProcessOneAsync_ProviderError_MarksThePageConnectionDegraded_WithTheClassifiedCode()
    {
        var actor = new PlatformActorId(Guid.NewGuid());
        var connection = MakeConnection();

        var (outcome, _) = await RunAsync(
            MakeRequest($"actor:{actor.Value}"), MakeBinding(actor, insideWindow: true), connection,
            TaggedTemplate, client: null,
            MessengerSendResult.Failed(MessengerSendFailureReason.ProviderError, "meta_401"));

        Assert.False(outcome);
        Assert.Equal(MessengerPageConnectionStatus.Degraded, connection.Status);
        Assert.Equal("meta_401", connection.DegradeReason);
    }

    // A ProviderError the adapter could not classify (no HTTP status available, e.g. a transport
    // exception) still degrades the connection — the classification is a nicer DegradeReason, not a
    // precondition for recording the transition at all.
    [Fact]
    public async Task ProcessOneAsync_ProviderErrorWithNoClassifiedCode_DegradesWithAGenericReason()
    {
        var actor = new PlatformActorId(Guid.NewGuid());
        var connection = MakeConnection();

        await RunAsync(
            MakeRequest($"actor:{actor.Value}"), MakeBinding(actor, insideWindow: true), connection,
            TaggedTemplate, client: null, MessengerSendResult.Failed(MessengerSendFailureReason.ProviderError));

        Assert.Equal(MessengerPageConnectionStatus.Degraded, connection.Status);
        Assert.Equal("meta_error", connection.DegradeReason);
    }

    // #5024 — the other three failure reasons are precondition failures the worker (or the adapter's own
    // pre-checks) already caught, not evidence the Page's token/session misbehaved. Marking Degraded for
    // these would tell a studio to reconnect a Page that was never the problem.
    [Theory]
    [InlineData(MessengerSendFailureReason.OutsideWindow)]
    [InlineData(MessengerSendFailureReason.TemplateNotApproved)]
    [InlineData(MessengerSendFailureReason.PageNotConnected)]
    public async Task ProcessOneAsync_NonProviderFailure_DoesNotTouchThePageConnectionHealth(MessengerSendFailureReason reason)
    {
        var actor = new PlatformActorId(Guid.NewGuid());
        var connection = MakeConnection();

        await RunAsync(
            MakeRequest($"actor:{actor.Value}"), MakeBinding(actor, insideWindow: true), connection,
            TaggedTemplate, client: null, MessengerSendResult.Failed(reason));

        Assert.Equal(MessengerPageConnectionStatus.Connected, connection.Status);
        Assert.Null(connection.DegradeReason);
    }

    // #5024 — a Degraded connection is deliberately still attempted (see the worker's own comment), so a
    // send that gets through past that point is the recovery signal; nothing else clears Degraded today.
    [Fact]
    public async Task ProcessOneAsync_SendSucceeds_MarksThePageConnectionHealthy()
    {
        var actor = new PlatformActorId(Guid.NewGuid());
        var connection = MakeConnection();
        connection.MarkDegraded("meta_401", DateTimeOffset.UtcNow.AddMinutes(-5));

        var (outcome, _) = await RunAsync(
            MakeRequest($"actor:{actor.Value}"), MakeBinding(actor, insideWindow: true), connection,
            TaggedTemplate, client: null, MessengerSendResult.Sent("provider-msg-recovered"));

        Assert.True(outcome);
        Assert.Equal(MessengerPageConnectionStatus.Connected, connection.Status);
        Assert.Null(connection.DegradeReason);
    }

    // The gate is the binding's OWN Page, not "any Page on this surface": a studio that moved from Page A
    // to Page B leaves bindings naming A, and sending to A's URL with B's token fails at Meta.
    [Fact]
    public async Task ProcessOneAsync_ConnectionIsForADifferentPage_MarksFailedPageNotConnected()
    {
        var actor = new PlatformActorId(Guid.NewGuid());
        var otherPage = MessengerPageConnection.Connect(
            Tenant, new MetaPageId("page-2"), MessengerSurface.Facebook, "token", DateTimeOffset.UtcNow);

        var (outcome, notification) = await RunAsync(
            MakeRequest($"actor:{actor.Value}"), MakeBinding(actor, insideWindow: true), otherPage,
            TaggedTemplate, client: null, MessengerSendResult.Sent("never-sent"));

        Assert.False(outcome);
        Assert.Equal(DomainErrorCodes.Messenger.PageNotConnected, notification.FailureCode);
    }

    // The dispatcher addresses the person by the BINDING's page and surface — the notification carries
    // neither, so a binding on Instagram must not be sent through a Facebook address.
    [Fact]
    public async Task ProcessOneAsync_SendsWithTheBindingsPsidPageAndSurface()
    {
        var actor = new PlatformActorId(Guid.NewGuid());
        var sender = new FakeMessengerSender(MessengerSendResult.Sent("ok"));
        var notification = MakeRequest($"actor:{actor.Value}");
        var notifications = new FakeNotificationRepository();
        await notifications.TryAddAsync(notification, CancellationToken.None);
        var pages = new FakePageConnectionRepository(MakeConnection(MessengerSurface.Instagram));

        await MessengerNotificationDispatchWorker.ProcessOneAsync(
            notification,
            new FakeBindingRepository(MakeBinding(actor, insideWindow: true, MessengerSurface.Instagram)),
            pages,
            new FakeTemplateRegistry(TaggedTemplate),
            new FakeClientRepository(),
            sender,
            new MarkNotificationSentHandler(notifications),
            new MarkNotificationFailedHandler(notifications),
            new MarkNotificationUndeliverableHandler(notifications),
            new MarkMessengerPageDegradedHandler(pages),
            new MarkMessengerPageHealthyHandler(pages),
            platform: null,
            NullLogger.Instance,
            CancellationToken.None);

        Assert.Equal(Psid, sender.LastPsid);
        Assert.Equal(Page, sender.LastPageId);
        Assert.Equal(MessengerSurface.Instagram, sender.LastSurface);
        Assert.Equal(1, sender.CallCount);
    }

    // AC3's second half — a tenant's broken Messenger config isolates to the Messenger batch. The other
    // channels' requests are not even returned by the poll this worker makes.
    [Fact]
    public async Task MessengerPoll_DoesNotTouchOtherChannelsRequests()
    {
        var notifications = new FakeNotificationRepository();
        var actor = new PlatformActorId(Guid.NewGuid());
        var messenger = MakeRequest($"actor:{actor.Value}");
        var email = NotificationRequest.Create(Tenant, NotificationChannel.Email, "booking.confirmed", $"actor:{actor.Value}", "corr-email", true, false);
        var telegram = NotificationRequest.Create(Tenant, NotificationChannel.Telegram, "booking.confirmed", $"actor:{actor.Value}", "corr-tg", true, false);
        await notifications.TryAddAsync(messenger, CancellationToken.None);
        await notifications.TryAddAsync(email, CancellationToken.None);
        await notifications.TryAddAsync(telegram, CancellationToken.None);

        var due = await notifications.GetDueForDeliveryAsync(NotificationChannel.Messenger, 3, 25, CancellationToken.None);
        Assert.Equal([messenger.Id], due.Select(n => n.Id));

        // The Messenger one fails for want of a Page; the other two are untouched by that.
        foreach (var notification in due)
        {
            var pages = new FakePageConnectionRepository();
            await MessengerNotificationDispatchWorker.ProcessOneAsync(
                notification,
                new FakeBindingRepository(MakeBinding(actor, insideWindow: true)),
                pages,
                new FakeTemplateRegistry(TaggedTemplate),
                new FakeClientRepository(),
                new FakeMessengerSender(MessengerSendResult.Sent("never")),
                new MarkNotificationSentHandler(notifications),
                new MarkNotificationFailedHandler(notifications),
                new MarkNotificationUndeliverableHandler(notifications),
                new MarkMessengerPageDegradedHandler(pages),
                new MarkMessengerPageHealthyHandler(pages),
                platform: null,
                NullLogger.Instance,
                CancellationToken.None);
        }

        Assert.Equal(DomainErrorCodes.Messenger.PageNotConnected, messenger.FailureCode);
        Assert.Equal(NotificationDeliveryStatus.Requested, email.Status);
        Assert.Equal(NotificationDeliveryStatus.Requested, telegram.Status);
    }

    // A person bound on two surfaces whose studio connected only one of them is reachable — the
    // unconnected binding must not decide the outcome just by sorting first.
    [Fact]
    public async Task ProcessOneAsync_OneBindingHasNoConnectedPage_FallsThroughToTheOneThatDoes()
    {
        var actor = new PlatformActorId(Guid.NewGuid());
        var instagram = MakeBinding(actor, insideWindow: true, MessengerSurface.Instagram);
        var facebook = MakeBinding(actor, insideWindow: true, MessengerSurface.Facebook);
        var sender = new FakeMessengerSender(MessengerSendResult.Sent("provider-msg-fb"));
        var notification = MakeRequest($"actor:{actor.Value}");
        var notifications = new FakeNotificationRepository();
        await notifications.TryAddAsync(notification, CancellationToken.None);
        var pages = new FakePageConnectionRepository(MakeConnection(MessengerSurface.Facebook)); // Instagram is not connected

        var outcome = await MessengerNotificationDispatchWorker.ProcessOneAsync(
            notification,
            new FakeBindingRepository(instagram, facebook),
            pages,
            new FakeTemplateRegistry(TaggedTemplate),
            new FakeClientRepository(),
            sender,
            new MarkNotificationSentHandler(notifications),
            new MarkNotificationFailedHandler(notifications),
            new MarkNotificationUndeliverableHandler(notifications),
            new MarkMessengerPageDegradedHandler(pages),
            new MarkMessengerPageHealthyHandler(pages),
            platform: null,
            NullLogger.Instance,
            CancellationToken.None);

        Assert.True(outcome);
        Assert.Equal(MessengerSurface.Facebook, sender.LastSurface);
    }

    // AUD-NOTI-019 (#8691) — a sender that throws used to escape to the tick-level catch: the row stayed Requested and RetryCount never moved.
    // Control: ProcessOneAsync_ActorRecipientRef_ResolvesAndSends delivers through the same wiring.
    private sealed class FixedClock(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }

    private sealed class ThrowingMessengerSender(Exception exception) : IMessengerSender
    {
        public Task<MessengerSendResult> SendAsync(
            TenantId tenantId, string psid, MetaPageId pageId, MessengerSurface surface,
            string templateKey, string? userLocale, bool isWithinMessagingWindow, CancellationToken ct,
            IReadOnlyDictionary<string, string>? parameters = null) => throw exception;
    }

    [Fact]
    public async Task ProcessOneAsync_UnmappedSenderException_MarksFailedWithAFixedCode_AndRetryCountReachesTheCeiling()
    {
        var actor = new PlatformActorId(Guid.NewGuid());
        var notification = MakeRequest($"actor:{actor.Value}");
        var notifications = new FakeNotificationRepository();
        await notifications.TryAddAsync(notification, CancellationToken.None);
        var pages = new FakePageConnectionRepository(MakeConnection());
        var instant = new DateTimeOffset(2026, 10, 27, 9, 30, 0, TimeSpan.Zero);
        const int ceiling = 3;

        for (var attempt = 1; attempt <= ceiling; attempt++)
        {
            var outcome = await MessengerNotificationDispatchWorker.ProcessOneAsync(
                notification,
                new FakeBindingRepository(MakeBinding(actor, insideWindow: true)),
                pages,
                new FakeTemplateRegistry(TaggedTemplate),
                new FakeClientRepository(),
                new ThrowingMessengerSender(new HttpRequestException("graph.facebook.com unreachable")),
                new MarkNotificationSentHandler(notifications),
                new MarkNotificationFailedHandler(notifications),
                new MarkNotificationUndeliverableHandler(notifications),
                new MarkMessengerPageDegradedHandler(pages),
                new MarkMessengerPageHealthyHandler(pages),
                platform: null,
                NullLogger.Instance,
                CancellationToken.None,
                new FixedClock(instant));

            Assert.False(outcome);
            Assert.Equal(NotificationDeliveryStatus.Failed, notification.Status);
            Assert.Equal(attempt, notification.RetryCount);
            Assert.Equal(DomainErrorCodes.Notification.DeliveryFailed, notification.FailureCode);
            Assert.Equal(attempt < ceiling, notification.WillRetry);
            Assert.Equal(instant, notification.FailedAtUtc);
        }
    }

    private sealed class FakeMessengerSender(MessengerSendResult result) : IMessengerSender
    {
        public int CallCount { get; private set; }
        public string? LastPsid { get; private set; }
        public MetaPageId LastPageId { get; private set; }
        public MessengerSurface LastSurface { get; private set; }
        public bool LastIsWithinMessagingWindow { get; private set; }

        public Task<MessengerSendResult> SendAsync(
            TenantId tenantId, string psid, MetaPageId pageId, MessengerSurface surface,
            string templateKey, string? userLocale, bool isWithinMessagingWindow, CancellationToken ct,
            IReadOnlyDictionary<string, string>? parameters = null)
        {
            CallCount++;
            LastPsid = psid;
            LastPageId = pageId;
            LastSurface = surface;
            LastIsWithinMessagingWindow = isWithinMessagingWindow;
            return Task.FromResult(result);
        }
    }

    private sealed class FakeTemplateRegistry(MessengerTemplate? template) : IMessengerTemplateRegistry
    {
        public MessengerTemplate? Resolve(string templateKey, string locale, IReadOnlyDictionary<string, string>? parameters = null) => template;
    }

    private sealed class FakeBindingRepository(params MessengerIdentityBinding?[] bindings) : IMessengerIdentityBindingRepository
    {
        private readonly MessengerIdentityBinding[] _bindings = [.. bindings.Where(b => b is not null)!];

        public Task<MessengerIdentityBinding?> FindAsync(TenantId tenantId, MetaPageId pageId, MessengerSurface surface, string pageScopedUserId, CancellationToken ct) =>
            throw new NotSupportedException();

        public Task<MessengerIdentityBinding?> FindActiveByActorIdAsync(TenantId tenantId, PlatformActorId actorId, MetaPageId pageId, MessengerSurface surface, CancellationToken ct) =>
            throw new NotSupportedException();

        // Deliberately unordered, like the real repository: the worker must impose its own order.
        public Task<IReadOnlyList<MessengerIdentityBinding>> FindAllForActorAsync(TenantId tenantId, PlatformActorId actorId, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<MessengerIdentityBinding>>(
                [.. _bindings.Where(b => b.TenantId == tenantId && b.ActorId == actorId)]);

        public Task AddAsync(MessengerIdentityBinding b, CancellationToken ct) => Task.CompletedTask;
        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class FakePageConnectionRepository(params MessengerPageConnection[] connections) : IMessengerPageConnectionRepository
    {
        // Matches by page AND surface, exactly as the real query does — including returning Disconnected
        // rows, which is why the worker checks Status itself rather than trusting this lookup.
        public Task<MessengerPageConnection?> FindAsync(TenantId tenantId, MetaPageId pageId, MessengerSurface surface, CancellationToken ct) =>
            Task.FromResult(connections.FirstOrDefault(c =>
                c.TenantId == tenantId && c.PageId == pageId && c.Surface == surface));

        public Task<MessengerPageConnection?> FindConnectedByTenantAsync(TenantId tenantId, MessengerSurface surface, CancellationToken ct) =>
            Task.FromResult(connections.FirstOrDefault(c =>
                c.TenantId == tenantId && c.Surface == surface && c.Status != MessengerPageConnectionStatus.Disconnected));

        public Task<IReadOnlyList<MessengerPageConnection>> ListLiveByTenantAsync(TenantId tenantId, MessengerSurface surface, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<MessengerPageConnection>>(connections.Where(c =>
                c.TenantId == tenantId && c.Surface == surface && c.Status != MessengerPageConnectionStatus.Disconnected).ToList());

        // #3858's inbound-webhook lookup — resolves the tenant FROM the page, so deliberately not
        // tenant-scoped. The dispatcher never calls it; implemented because the interface declares it.
        public Task<MessengerPageConnection?> FindByPageIdAcrossTenantsAsync(MetaPageId pageId, MessengerSurface surface, CancellationToken ct) =>
            Task.FromResult(connections.FirstOrDefault(c => c.PageId == pageId && c.Surface == surface));

        public Task AddAsync(MessengerPageConnection c, CancellationToken ct) => Task.CompletedTask;
        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class FakeNotificationRepository : INotificationRepository
    {
        private readonly List<NotificationRequest> _store = [];

        public Task<NotificationRequest?> FindAsync(NotificationId id, TenantId? tenantId, CancellationToken ct) =>
            Task.FromResult(_store.FirstOrDefault(n => n.Id == id && n.TenantIdOrNull == tenantId));
        public Task<IReadOnlyList<NotificationRequest>> GetInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => Task.FromResult<IReadOnlyList<NotificationRequest>>([]);
        public Task<IReadOnlyList<NotificationRequest>> GetPendingAsync(TenantId tenantId, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<NotificationRequest>>([.. _store.Where(n => n.TenantIdOrNull == tenantId)]);
        public Task<IReadOnlyList<NotificationRequest>> GetDueForDeliveryAsync(NotificationChannel channel, int maxRetryCount, int batchSize, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<NotificationRequest>>([.. _store.Where(n => n.Channel == channel)]);
        public Task<IReadOnlyList<NotificationRequest>> GetUnreadAsync(TenantId tenantId, NotificationChannel channel, string templateKey, DateTimeOffset requestedFromUtc, DateTimeOffset requestedToUtc, CancellationToken cancellationToken) => throw new NotSupportedException();
        public Task<int> GetUnreadCountAsync(TenantId tenantId, CancellationToken ct) => Task.FromResult(0);
        public Task<bool> ExistsForCorrelationAsync(TenantId? tenantId, string recipientRef, string correlationKey, NotificationChannel channel, string templateKey, CancellationToken ct) =>
            Task.FromResult(false);
        public Task<bool> ExistsAnyStatusForCorrelationAsync(TenantId? tenantId, string recipientRef, string correlationKey, NotificationChannel channel, string templateKey, CancellationToken ct) =>
            Task.FromResult(false);
        public Task MarkAllReadAsync(TenantId tenantId, DateTimeOffset readAtUtc, CancellationToken ct) => Task.CompletedTask;
        public Task<IReadOnlyList<NotificationRequest>> GetByRecipientRefsAsync(IReadOnlyCollection<string> recipientRefs, CancellationToken ct) =>
            Task.FromResult<IReadOnlyList<NotificationRequest>>([.. _store.Where(n => recipientRefs.Contains(n.RecipientRef))]);
        public Task<int> GetUnreadCountByRecipientRefsAsync(IReadOnlyCollection<string> recipientRefs, CancellationToken ct) => Task.FromResult(0);
        public Task MarkReadByRecipientRefsAsync(IReadOnlyCollection<string> recipientRefs, DateTimeOffset readAtUtc, CancellationToken ct) => Task.CompletedTask;
        public Task<int> MarkReadByIdForRecipientRefsAsync(NotificationId id, IReadOnlyCollection<string> recipientRefs, DateTimeOffset readAtUtc, CancellationToken ct) => Task.FromResult(0);
        public Task<bool> TryAddAsync(NotificationRequest notification, CancellationToken ct) { _store.Add(notification); return Task.FromResult(true); }
        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
    }

    private sealed class FakeClientRepository(Client? client = null) : IClientRepository
    {
        public Task<Client?> FindAsync(ClientId id, TenantId tenantId, CancellationToken ct) =>
            Task.FromResult(client is not null && client.Id == id && client.TenantId == tenantId ? client : null);

        public Task<Client?> FindByLinkedActorAsync(TenantId tenantId, PlatformActorId actorId, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Client>> GetByLinkedActorAcrossTenantsAsync(PlatformActorId actorId, CancellationToken ct) => throw new NotSupportedException();
        public Task<Client?> FindByEmailAsync(TenantId tenantId, string email, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Client>> FindByPhoneAsync(TenantId tenantId, string normalizedPhone, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Client>> SearchAsync(TenantId tenantId, string? searchTerm, int skip, int take, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Client>> GetByIdsAsync(TenantId tenantId, IReadOnlyCollection<ClientId> ids, CancellationToken ct) => throw new NotSupportedException();
        public Task<IReadOnlyList<Client>> GetJoinedInWindowAsync(TenantId tenantId, DateTimeOffset from, DateTimeOffset to, CancellationToken ct) => throw new NotSupportedException();
        public Task<int> CountAsync(TenantId tenantId, string? searchTerm, CancellationToken ct) => throw new NotSupportedException();
        public Task AddAsync(Client c, CancellationToken ct) => throw new NotSupportedException();
        public Task SaveChangesAsync(CancellationToken ct) => Task.CompletedTask;
    }

    // ── #7121 / DEC-167: the person's binding on the PLATFORM Page ──────────────────────────────────────

    private static readonly MetaPageId PlatformPage = new("fb-platform");

    private static PlatformMessengerOptions PlatformOptions() => new()
    {
        FacebookPageId = "fb-platform",
        InstagramAccountId = "ig-platform",
        InstagramUsername = "flowos.in.ua",
        PageAccessToken = "secret",
    };

    private static PlatformMessengerBinding MakePlatformBinding(
        PlatformActorId actor, MessengerSurface surface = MessengerSurface.Facebook)
    {
        var page = surface == MessengerSurface.Facebook ? PlatformPage : new MetaPageId("ig-platform");
        var binding = PlatformMessengerBinding.Issue(actor, surface, page, PlatformMessengerBinding.NewCode(), DateTimeOffset.UtcNow);
        binding.Activate(page, "platform-psid", "Person", "uk", DateTimeOffset.UtcNow);
        return binding;
    }

    private sealed class FakePlatformBindings(params PlatformMessengerBinding[] rows) : IPlatformMessengerBindingRepository
    {
        public int SaveCount { get; private set; }

        public Task<PlatformMessengerBinding?> FindByCodeAsync(string code, CancellationToken cancellationToken) =>
            Task.FromResult(rows.FirstOrDefault(b => b.Code == code));

        public Task<PlatformMessengerBinding?> FindActiveByActorAsync(PlatformActorId actorId, MessengerSurface surface, CancellationToken cancellationToken) =>
            Task.FromResult(rows.FirstOrDefault(b => b.ActorId == actorId && b.Surface == surface && b.IsActive));

        public Task<PlatformMessengerBinding?> FindUsableByPsidAsync(MetaPageId pageId, MessengerSurface surface, string pageScopedUserId, CancellationToken cancellationToken) =>
            Task.FromResult<PlatformMessengerBinding?>(null);

        public Task<IReadOnlyList<PlatformMessengerBinding>> FindLiveForActorAsync(PlatformActorId actorId, DateTimeOffset now, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<PlatformMessengerBinding>>(rows.Where(b => b.ActorId == actorId).ToList());

        public Task<IReadOnlyList<PlatformMessengerBinding>> FindAllForActorAsync(PlatformActorId actorId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<PlatformMessengerBinding>>(rows.Where(b => b.ActorId == actorId).ToList());

        public Task AddAsync(PlatformMessengerBinding binding, CancellationToken cancellationToken) => Task.CompletedTask;

        public Task SaveChangesAsync(CancellationToken cancellationToken)
        {
            SaveCount++;
            return Task.CompletedTask;
        }

        public void DiscardUnsavedChanges() { }
    }

    private sealed class FakePlatformSender(MessengerSendResult result) : IPlatformMessengerSender
    {
        public List<(string Psid, MetaPageId Page, MessengerSurface Surface, bool Within)> Calls { get; } = [];

        public Task<MessengerSendResult> SendAsync(
            string psid, MetaPageId pageId, MessengerSurface surface, string templateKey, string? userLocale,
            bool isWithinMessagingWindow, CancellationToken cancellationToken,
            IReadOnlyDictionary<string, string>? parameters = null)
        {
            Calls.Add((psid, pageId, surface, isWithinMessagingWindow));
            return Task.FromResult(result);
        }
    }

    private static async Task<(bool Outcome, NotificationRequest Notification, FakeMessengerSender Studio, FakePlatformSender Platform)>
        RunPlatformAsync(
            PlatformActorId actor,
            PlatformMessengerBinding[] platformBindings,
            MessengerIdentityBinding? studioBinding,
            MessengerSendResult platformResult,
            PlatformMessengerOptions? options = null,
            int retryCount = 0)
    {
        var notification = MakeRequest($"actor:{actor.Value}");
        for (var i = 0; i < retryCount; i++)
            notification.MarkFailed($"seed-{i}", DomainErrorCodes.Notification.DeliveryFailed, DateTimeOffset.UtcNow, willRetry: true);
        var notifications = new FakeNotificationRepository();
        await notifications.TryAddAsync(notification, CancellationToken.None);
        var pages = studioBinding is null ? new FakePageConnectionRepository() : new FakePageConnectionRepository(MakeConnection());
        var studio = new FakeMessengerSender(MessengerSendResult.Sent("studio-msg"));
        var platform = new FakePlatformSender(platformResult);

        var outcome = await MessengerNotificationDispatchWorker.ProcessOneAsync(
            notification,
            new FakeBindingRepository(studioBinding),
            pages,
            new FakeTemplateRegistry(TaggedTemplate),
            new FakeClientRepository(),
            studio,
            new MarkNotificationSentHandler(notifications),
            new MarkNotificationFailedHandler(notifications),
            new MarkNotificationUndeliverableHandler(notifications),
            new MarkMessengerPageDegradedHandler(pages),
            new MarkMessengerPageHealthyHandler(pages),
            new PlatformMessengerDelivery(new FakePlatformBindings(platformBindings), platform, options ?? PlatformOptions()),
            NullLogger.Instance,
            CancellationToken.None);

        return (outcome, notification, studio, platform);
    }

    [Fact]
    public async Task Platform_ABindingOnThePlatformPage_Sends_WithNoTenantPageAndNoStudioConnection()
    {
        var actor = PlatformActorId.New();
        var binding = MakePlatformBinding(actor);

        var (outcome, notification, studio, platform) = await RunPlatformAsync(
            actor, [binding], studioBinding: null, MessengerSendResult.Sent("platform-msg"));

        Assert.True(outcome);
        Assert.Equal(NotificationDeliveryStatus.Sent, notification.Status);
        var call = Assert.Single(platform.Calls);
        Assert.Equal(("platform-psid", PlatformPage, MessengerSurface.Facebook), (call.Psid, call.Page, call.Surface));
        Assert.True(call.Within);
        Assert.Equal(0, studio.CallCount);
    }

    // The platform binding is preferred; the studio one is the legacy path.
    [Fact]
    public async Task Platform_BindingWinsOverAStudioBinding_ForTheSamePerson()
    {
        var actor = PlatformActorId.New();

        var (_, _, studio, platform) = await RunPlatformAsync(
            actor, [MakePlatformBinding(actor)], MakeBinding(actor, insideWindow: true), MessengerSendResult.Sent("platform-msg"));

        Assert.Single(platform.Calls);
        Assert.Equal(0, studio.CallCount);
    }

    [Fact]
    public async Task Platform_WithNoPlatformBinding_FallsThroughToTheStudioPath()
    {
        var actor = PlatformActorId.New();
        var other = MakePlatformBinding(PlatformActorId.New());

        var (outcome, _, studio, platform) = await RunPlatformAsync(
            actor, [other], MakeBinding(actor, insideWindow: true), MessengerSendResult.Sent("platform-msg"));

        Assert.True(outcome);
        Assert.Empty(platform.Calls);
        Assert.Equal(1, studio.CallCount);
    }

    [Fact]
    public async Task Platform_ARevokedBinding_IsNotSentTo()
    {
        var actor = PlatformActorId.New();
        var binding = MakePlatformBinding(actor);
        binding.Revoke("user", DateTimeOffset.UtcNow);

        var (outcome, notification, _, platform) = await RunPlatformAsync(
            actor, [binding], studioBinding: null, MessengerSendResult.Sent("x"));

        Assert.False(outcome);
        Assert.Empty(platform.Calls);
        Assert.Equal(NotificationDeliveryStatus.Undeliverable, notification.Status);
    }

    // A PSID is valid on one Page only: if the operator changed the configured account, the old binding is
    // undeliverable rather than posted to a Page that never saw the person.
    [Fact]
    public async Task Platform_ABindingMadeAgainstAnotherPage_IsNotSentTo()
    {
        var actor = PlatformActorId.New();
        var options = PlatformOptions();
        options.FacebookPageId = "a-different-page";

        var (_, notification, _, platform) = await RunPlatformAsync(
            actor, [MakePlatformBinding(actor)], studioBinding: null, MessengerSendResult.Sent("x"), options);

        Assert.Empty(platform.Calls);
        Assert.Equal(NotificationDeliveryStatus.Undeliverable, notification.Status);
    }

    [Fact]
    public async Task Platform_AnUnconfiguredSurface_IsNotSentTo()
    {
        var actor = PlatformActorId.New();
        var options = PlatformOptions();
        options.PageAccessToken = null;

        var (_, _, _, platform) = await RunPlatformAsync(
            actor, [MakePlatformBinding(actor)], studioBinding: null, MessengerSendResult.Sent("x"), options);

        Assert.Empty(platform.Calls);
    }

    [Fact]
    public async Task Platform_ARecipientWhoBlockedThePage_MarksTheBindingFailed_AndTheNotificationFailedWithItsOwnCode()
    {
        var actor = PlatformActorId.New();
        var binding = MakePlatformBinding(actor);

        var (outcome, notification, _, _) = await RunPlatformAsync(
            actor, [binding], studioBinding: null,
            MessengerSendResult.Failed(MessengerSendFailureReason.RecipientUnreachable));

        Assert.False(outcome);
        Assert.Equal(PlatformMessengerBindingStatus.Failed, binding.Status);
        Assert.Equal(NotificationDeliveryStatus.Failed, notification.Status);
        Assert.Equal(DomainErrorCodes.Messenger.RecipientUnreachable, notification.FailureCode);
    }

    // A rate limit or an outage says nothing about the person — their binding must survive it.
    [Fact]
    public async Task Platform_ATransientProviderError_LeavesTheBindingActive()
    {
        var actor = PlatformActorId.New();
        var binding = MakePlatformBinding(actor);

        var (outcome, notification, _, _) = await RunPlatformAsync(
            actor, [binding], studioBinding: null,
            MessengerSendResult.Failed(MessengerSendFailureReason.ProviderError, "meta_429"));

        Assert.False(outcome);
        Assert.True(binding.IsActive);
        Assert.Equal(DomainErrorCodes.Notification.DeliveryFailed, notification.FailureCode);
    }

    [Fact]
    public async Task Platform_InstagramAndFacebook_ThePersonMostRecentlyHeardFromIsUsed()
    {
        var actor = PlatformActorId.New();
        var facebook = MakePlatformBinding(actor, MessengerSurface.Facebook);
        var instagram = MakePlatformBinding(actor, MessengerSurface.Instagram);
        instagram.RecordInboundMessage(DateTimeOffset.UtcNow.AddMinutes(5));

        var (_, _, _, platform) = await RunPlatformAsync(
            actor, [facebook, instagram], studioBinding: null, MessengerSendResult.Sent("m"));

        Assert.Equal(MessengerSurface.Instagram, Assert.Single(platform.Calls).Surface);
    }

    // A platform failure must not cost the notification when the studio Page can still deliver it.
    [Theory]
    [InlineData(MessengerSendFailureReason.RecipientUnreachable, null)]
    [InlineData(MessengerSendFailureReason.ProviderError, "meta_401")]
    public async Task Platform_AFailedSend_FallsThroughToTheStudioPage_InTheSameAttempt(
        MessengerSendFailureReason reason, string? providerCode)
    {
        var actor = PlatformActorId.New();
        var platformBinding = MakePlatformBinding(actor);

        var (outcome, notification, studio, platform) = await RunPlatformAsync(
            actor, [platformBinding], MakeBinding(actor, insideWindow: true), MessengerSendResult.Failed(reason, providerCode));

        Assert.True(outcome);
        Assert.Equal(NotificationDeliveryStatus.Sent, notification.Status);
        Assert.Single(platform.Calls);
        Assert.Equal(1, studio.CallCount);
    }

    // With nothing else to offer, the platform failure is the notification's own — not "undeliverable".
    [Fact]
    public async Task Platform_AFailedSend_WithNoStudioPage_FailsTheNotificationWithThePlatformReason()
    {
        var actor = PlatformActorId.New();

        var (outcome, notification, studio, _) = await RunPlatformAsync(
            actor, [MakePlatformBinding(actor)], studioBinding: null,
            MessengerSendResult.Failed(MessengerSendFailureReason.ProviderError, "meta_401"));

        Assert.False(outcome);
        Assert.Equal(0, studio.CallCount);
        Assert.Equal(NotificationDeliveryStatus.Failed, notification.Status);
        Assert.Equal(DomainErrorCodes.Notification.DeliveryFailed, notification.FailureCode);
    }

    // Facebook failing must not stop Instagram being tried when the person is reachable there.
    [Fact]
    public async Task Platform_WhenTheFirstBindingFails_TheNextOneIsTried()
    {
        var actor = PlatformActorId.New();
        var facebook = MakePlatformBinding(actor, MessengerSurface.Facebook);
        var instagram = MakePlatformBinding(actor, MessengerSurface.Instagram);
        facebook.RecordInboundMessage(DateTimeOffset.UtcNow.AddMinutes(5));   // the most recently heard from → tried first
        var sender = new SequencedPlatformSender(
            MessengerSendResult.Failed(MessengerSendFailureReason.ProviderError, "meta_429"),
            MessengerSendResult.Sent("ig-msg"));

        var (outcome, notification) = await RunPlatformWithAsync(actor, [facebook, instagram], sender);

        Assert.True(outcome);
        Assert.Equal(NotificationDeliveryStatus.Sent, notification.Status);
        Assert.Equal([MessengerSurface.Facebook, MessengerSurface.Instagram], sender.Surfaces);
    }

    private sealed class SequencedPlatformSender(params MessengerSendResult[] results) : IPlatformMessengerSender
    {
        private int _next;
        public List<MessengerSurface> Surfaces { get; } = [];

        public Task<MessengerSendResult> SendAsync(
            string psid, MetaPageId pageId, MessengerSurface surface, string templateKey, string? userLocale,
            bool isWithinMessagingWindow, CancellationToken cancellationToken,
            IReadOnlyDictionary<string, string>? parameters = null)
        {
            Surfaces.Add(surface);
            return Task.FromResult(results[Math.Min(_next++, results.Length - 1)]);
        }
    }

    private static async Task<(bool Outcome, NotificationRequest Notification)> RunPlatformWithAsync(
        PlatformActorId actor, PlatformMessengerBinding[] bindings, IPlatformMessengerSender sender)
    {
        var notification = MakeRequest($"actor:{actor.Value}");
        var notifications = new FakeNotificationRepository();
        await notifications.TryAddAsync(notification, CancellationToken.None);
        var pages = new FakePageConnectionRepository();

        var outcome = await MessengerNotificationDispatchWorker.ProcessOneAsync(
            notification, new FakeBindingRepository(), pages, new FakeTemplateRegistry(TaggedTemplate),
            new FakeClientRepository(), new FakeMessengerSender(MessengerSendResult.Sent("studio")),
            new MarkNotificationSentHandler(notifications), new MarkNotificationFailedHandler(notifications),
            new MarkNotificationUndeliverableHandler(notifications), new MarkMessengerPageDegradedHandler(pages),
            new MarkMessengerPageHealthyHandler(pages),
            new PlatformMessengerDelivery(new FakePlatformBindings(bindings), sender, PlatformOptions()),
            NullLogger.Instance, CancellationToken.None);

        return (outcome, notification);
    }
}
