using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Domain.Privacy;
using FlowOS.Web.Platform;
using FlowOS.Web.Privacy;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #3883 — all four privacy events reached the outbox with no subscriber, so a GDPR request notified nobody
// at either end. These tests cover what the handlers must actually get right: WHO is addressed (the role
// holders on arrival, the subject on resolution), that a replay produces one notification and not two, and
// that the operator's rejection reason never travels to the person.
public sealed class PrivacyRequestNotificationHandlerTests
{
    // ParameterValues is flattened to a string on purpose: it keeps the record's structural equality usable
    // for the replay assertions, and it is exactly the surface a rejection reason could ride in on.
    private sealed record Attempt(
        TenantId TenantId, NotificationChannel Channel, string RecipientRef, string TemplateKey, string CorrelationKey, string ParameterValues);

    // Mirrors the real guard: a (tenant, recipient, correlation, channel, template) already requested is
    // refused by TryAddAsync, which is how the database rejects a replay.
    private static (RequestNotificationHandler Request, List<Attempt> Attempted, HashSet<string> Existing) BuildNotifications()
    {
        var attempted = new List<Attempt>();
        var existing = new HashSet<string>(StringComparer.Ordinal);

        var notifications = Substitute.For<INotificationRepository>();
        notifications.ExistsForCorrelationAsync(
            Arg.Any<TenantId>(), Arg.Any<string>(), Arg.Any<string>(), Arg.Any<NotificationChannel>(), Arg.Any<string>(), Arg.Any<CancellationToken>())
            .Returns(false);
        notifications.TryAddAsync(Arg.Any<NotificationRequest>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                var request = ci.ArgAt<NotificationRequest>(0);
                var key = $"{request.TenantId}|{request.RecipientRef}|{request.CorrelationKey}|{request.Channel}|{request.TemplateKey}";
                attempted.Add(new Attempt(
                    request.TenantId, request.Channel, request.RecipientRef, request.TemplateKey, request.CorrelationKey,
                    string.Join("|", request.Parameters.Values)));
                return Task.FromResult(existing.Add(key));
            });

        var request = new RequestNotificationHandler(
            notifications,
            Substitute.For<INotificationPreferenceRepository>(),
            Substitute.For<IPlatformNotificationPreferenceRepository>(),
            Substitute.For<IQuietHoursRepository>(),
            Substitute.For<IDigestPreferenceRepository>(),
            Substitute.For<ITenantNotificationDefaultsRepository>());

        return (request, attempted, existing);
    }

    private static IPlatformAdminResolver AdminsAre(params Guid[] actorIds)
    {
        var resolver = Substitute.For<IPlatformAdminResolver>();
        resolver.ResolveAdminActorsAsync(Arg.Any<CancellationToken>())
            .Returns(actorIds.Select(id => new PlatformActorId(id)).ToList());
        return resolver;
    }

    /// <summary>
    /// The outbox row a REAL event produces — serialised exactly as <c>DomainEventOutboxInterceptor</c>
    /// does it, and typed by the same <c>GetType().FullName</c> the drainer routes on.
    /// </summary>
    /// <remarks>
    /// Hand-shaping the JSON as an anonymous object would check each handler against a payload written to
    /// agree with it, and #2555 is what that costs: three green tests over a waitlist that never moved,
    /// because nothing ever serialised the real event. Here the event record is the source, so a field
    /// renamed on it — or an enum that does not round-trip — fails these tests instead of shipping.
    ///
    /// The aggregate is IPlatformOwned, so the interceptor writes the row with NO tenant. That is not
    /// incidental: it is why the handler has to supply one at all.
    /// </remarks>
    private static OutboxMessage AnOutboxRowFor(object domainEvent) =>
        OutboxMessage.For(
            null,
            domainEvent.GetType().FullName!,
            JsonSerializer.Serialize(domainEvent, domainEvent.GetType()),
            DateTimeOffset.UtcNow);

    private static OutboxMessage ARequestedMessage(Guid actorId, Guid requestId, PrivacyRequestType requestType) =>
        AnOutboxRowFor(requestType == PrivacyRequestType.DataExport
            ? new DataExportRequested(new PlatformActorId(actorId), new PrivacyRequestId(requestId), DateTimeOffset.UtcNow)
            : new AccountDeletionRequested(new PlatformActorId(actorId), new PrivacyRequestId(requestId), DateTimeOffset.UtcNow));

    private static OutboxMessage ACompletedMessage(Guid actorId, Guid requestId, PrivacyRequestType requestType) =>
        AnOutboxRowFor(new PrivacyRequestCompleted(
            new PlatformActorId(actorId), new PrivacyRequestId(requestId), requestType,
            "operator@flowos.app", DateTimeOffset.UtcNow));

    private static OutboxMessage ARejectedMessage(
        Guid actorId, Guid requestId, PrivacyRequestType requestType, string reason) =>
        AnOutboxRowFor(new PrivacyRequestRejected(
            new PlatformActorId(actorId), new PrivacyRequestId(requestId), requestType,
            "operator@flowos.app", reason, DateTimeOffset.UtcNow));

    [Fact]
    public async Task Arrival_NotifiesEveryPlatformAdmin_OnBothChannels_UnderThePlatformTenant()
    {
        var (request, attempted, _) = BuildNotifications();
        var firstAdmin = Guid.NewGuid();
        var secondAdmin = Guid.NewGuid();
        var requestId = Guid.NewGuid();
        var handler = new DataExportRequestedNotificationHandler(
            request, AdminsAre(firstAdmin, secondAdmin), NullLogger<DataExportRequestedNotificationHandler>.Instance);

        await handler.HandleAsync(
            ARequestedMessage(Guid.NewGuid(), requestId, PrivacyRequestType.DataExport), CancellationToken.None);

        Assert.Equal(4, attempted.Count);
        foreach (var admin in new[] { firstAdmin, secondAdmin })
        {
            Assert.Contains(attempted, a =>
                a.RecipientRef == $"actor:{admin}" && a.Channel == NotificationChannel.Email);
            Assert.Contains(attempted, a =>
                a.RecipientRef == $"actor:{admin}" && a.Channel == NotificationChannel.InApp);
        }

        // The privacy request's own id is the correlation key — the thing a replay collides on.
        Assert.All(attempted, a => Assert.Equal(requestId.ToString(), a.CorrelationKey));
        Assert.All(attempted, a => Assert.Equal(PrivacyNotificationTemplateKeys.ExportRequested, a.TemplateKey));
        Assert.All(attempted, a => Assert.Equal(TenantId.Platform, a.TenantId));
    }

    [Fact]
    public async Task Arrival_AddressesTheAdmins_NotTheSubject()
    {
        // The subject asked; the operators are told. Addressing the person who made the request would be
        // the same silence with extra steps.
        var (request, attempted, _) = BuildNotifications();
        var admin = Guid.NewGuid();
        var subject = Guid.NewGuid();
        var handler = new AccountDeletionRequestedNotificationHandler(
            request, AdminsAre(admin), NullLogger<AccountDeletionRequestedNotificationHandler>.Instance);

        await handler.HandleAsync(
            ARequestedMessage(subject, Guid.NewGuid(), PrivacyRequestType.AccountDeletion), CancellationToken.None);

        Assert.NotEmpty(attempted);
        Assert.DoesNotContain(attempted, a => a.RecipientRef == $"actor:{subject}");
        Assert.All(attempted, a => Assert.Equal($"actor:{admin}", a.RecipientRef));
        Assert.All(attempted, a => Assert.Equal(PrivacyNotificationTemplateKeys.DeletionRequested, a.TemplateKey));
    }

    [Fact]
    public async Task Arrival_WithNoRoleHolders_RequestsNothingAndDoesNotThrow()
    {
        // An environment where nobody holds the role has nobody to tell. Retrying cannot grant it, so the
        // handler must complete — a throw here would jam the outbox row forever.
        var (request, attempted, _) = BuildNotifications();
        var handler = new DataExportRequestedNotificationHandler(
            request, AdminsAre(), NullLogger<DataExportRequestedNotificationHandler>.Instance);

        await handler.HandleAsync(
            ARequestedMessage(Guid.NewGuid(), Guid.NewGuid(), PrivacyRequestType.DataExport), CancellationToken.None);

        Assert.Empty(attempted);
    }

    [Fact]
    public async Task Arrival_Replay_AddsNoSecondNotification()
    {
        var (request, attempted, _) = BuildNotifications();
        var admin = Guid.NewGuid();
        var requestId = Guid.NewGuid();
        var handler = new DataExportRequestedNotificationHandler(
            request, AdminsAre(admin), NullLogger<DataExportRequestedNotificationHandler>.Instance);
        var message = ARequestedMessage(Guid.NewGuid(), requestId, PrivacyRequestType.DataExport);

        await handler.HandleAsync(message, CancellationToken.None);
        var afterFirst = attempted.Count;
        await handler.HandleAsync(message, CancellationToken.None);

        // Both deliveries ASK; the second is refused by the unique guard rather than by anything in the
        // handler, and the refusal is swallowed rather than jamming the drain. What must be exactly-once is
        // the notification, not the attempt.
        Assert.Equal(2, afterFirst);
        Assert.Equal(2, attempted.Distinct().Count());
    }

    [Theory]
    [InlineData(PrivacyRequestType.DataExport, PrivacyNotificationTemplateKeys.ExportCompleted)]
    [InlineData(PrivacyRequestType.AccountDeletion, PrivacyNotificationTemplateKeys.DeletionCompleted)]
    public async Task Completion_TellsTheSubject_WithTheTemplateForThatObligation(
        PrivacyRequestType requestType, string expectedTemplateKey)
    {
        var (request, attempted, _) = BuildNotifications();
        var subject = Guid.NewGuid();
        var requestId = Guid.NewGuid();
        var handler = new PrivacyRequestCompletedNotificationHandler(
            request, NullLogger<PrivacyRequestCompletedNotificationHandler>.Instance);

        await handler.HandleAsync(
            ACompletedMessage(subject, requestId, requestType), CancellationToken.None);

        Assert.Equal(2, attempted.Count);
        Assert.All(attempted, a => Assert.Equal($"actor:{subject}", a.RecipientRef));
        Assert.All(attempted, a => Assert.Equal(expectedTemplateKey, a.TemplateKey));
        Assert.All(attempted, a => Assert.Equal(requestId.ToString(), a.CorrelationKey));
        Assert.All(attempted, a => Assert.Equal(TenantId.Platform, a.TenantId));
    }

    [Theory]
    [InlineData(PrivacyRequestType.DataExport, PrivacyNotificationTemplateKeys.ExportRejected)]
    [InlineData(PrivacyRequestType.AccountDeletion, PrivacyNotificationTemplateKeys.DeletionRejected)]
    public async Task Rejection_TellsTheSubject_AndCarriesNothingOfTheOperatorsReason(
        PrivacyRequestType requestType, string expectedTemplateKey)
    {
        const string reason = "dup req — see ticket 41, told them by phone";
        var (request, attempted, _) = BuildNotifications();
        var subject = Guid.NewGuid();
        var handler = new PrivacyRequestRejectedNotificationHandler(
            request, NullLogger<PrivacyRequestRejectedNotificationHandler>.Instance);

        await handler.HandleAsync(
            ARejectedMessage(subject, Guid.NewGuid(), requestType, reason), CancellationToken.None);

        Assert.Equal(2, attempted.Count);
        Assert.All(attempted, a => Assert.Equal($"actor:{subject}", a.RecipientRef));
        Assert.All(attempted, a => Assert.Equal(expectedTemplateKey, a.TemplateKey));

        // The operator's note is an internal audit record in working shorthand (#3860). The message the
        // person reads is the localized template and nothing else, so the request must carry no parameters
        // at all — which is what makes the reason structurally unable to reach them.
        Assert.All(attempted, a => Assert.Equal(string.Empty, a.ParameterValues));
    }

    [Fact]
    public async Task Resolution_Replay_AddsNoSecondNotification()
    {
        var (request, attempted, _) = BuildNotifications();
        var handler = new PrivacyRequestCompletedNotificationHandler(
            request, NullLogger<PrivacyRequestCompletedNotificationHandler>.Instance);
        var message = ACompletedMessage(Guid.NewGuid(), Guid.NewGuid(), PrivacyRequestType.DataExport);

        await handler.HandleAsync(message, CancellationToken.None);
        await handler.HandleAsync(message, CancellationToken.None);

        Assert.Equal(2, attempted.Distinct().Count());
    }

    [Fact]
    public void EveryPrivacyTemplateKey_IsClassifiedTransactional()
    {
        // The classification is what makes these non-silenceable: an unregistered key falls back to
        // Operational, which is opt-outable — one preference toggle away from the silence #3883 ends.
        Assert.All(PrivacyNotificationTemplateKeys.All, key =>
        {
            Assert.True(NotificationTaxonomy.IsRegistered(key));
            Assert.False(NotificationTaxonomy.Classify(key).IsOptOutable);
        });
    }

    [Fact]
    public void EachHandler_SubscribesToTheTypeNameTheInterceptorActuallyWrites()
    {
        // The drainer routes on the event's GetType().FullName, and a handler's EventType is a hand-typed
        // string. A typo does not fail anything: the event is delivered to no subscriber and marked
        // handled, which is byte-for-byte the state this issue exists to end. So the two are compared
        // against each other rather than against a literal repeated here.
        var (request, _, _) = BuildNotifications();
        var admins = AdminsAre(Guid.NewGuid());

        Assert.Equal(
            typeof(DataExportRequested).FullName,
            new DataExportRequestedNotificationHandler(request, admins, NullLogger<DataExportRequestedNotificationHandler>.Instance).EventType);
        Assert.Equal(
            typeof(AccountDeletionRequested).FullName,
            new AccountDeletionRequestedNotificationHandler(request, admins, NullLogger<AccountDeletionRequestedNotificationHandler>.Instance).EventType);
        Assert.Equal(
            typeof(PrivacyRequestCompleted).FullName,
            new PrivacyRequestCompletedNotificationHandler(request, NullLogger<PrivacyRequestCompletedNotificationHandler>.Instance).EventType);
        Assert.Equal(
            typeof(PrivacyRequestRejected).FullName,
            new PrivacyRequestRejectedNotificationHandler(request, NullLogger<PrivacyRequestRejectedNotificationHandler>.Instance).EventType);
    }

    [Theory]
    [InlineData("{}")]
    [InlineData("null")]
    [InlineData(@"{""ActorId"":{""Value"":""11111111-1111-1111-1111-111111111111""}}")]
    public async Task UnreadablePayload_IsRefusedByName_NotByANullReference(string payloadJson)
    {
        // ThrowsAnyAsync would pass on the NullReferenceException the missing field causes further down,
        // certifying a guard that never ran — so the exception is asserted BY MESSAGE. The third case is
        // the one that matters most: a payload that deserializes fine and is still unusable.
        var (request, _, _) = BuildNotifications();
        var handler = new PrivacyRequestCompletedNotificationHandler(
            request, NullLogger<PrivacyRequestCompletedNotificationHandler>.Instance);
        var message = OutboxMessage.For(null, handler.EventType, payloadJson, DateTimeOffset.UtcNow);

        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.HandleAsync(message, CancellationToken.None));

        Assert.Equal("outbox.privacy_request_resolved_unreadable", thrown.Message);
    }

    [Fact]
    public async Task AResolutionWithNoRequestType_IsRefused_RatherThanReadAsAnExport()
    {
        // The sharp end of checking every member. RequestType is a non-nullable enum on the event, so an
        // absent value deserializes to ordinal 0 — DataExport — and nothing downstream can tell that from a
        // real export. Without this guard the subject of an ACCOUNT DELETION is told their data export is
        // done: a wrong statement about a legal obligation, delivered confidently, with nothing logged.
        var (request, attempted, _) = BuildNotifications();
        var handler = new PrivacyRequestCompletedNotificationHandler(
            request, NullLogger<PrivacyRequestCompletedNotificationHandler>.Instance);
        var payload = JsonSerializer.Serialize(new
        {
            ActorId = new { Value = Guid.NewGuid() },
            RequestId = new { Value = Guid.NewGuid() },
            ResolvedAtUtc = DateTimeOffset.UtcNow,
        });
        var message = OutboxMessage.For(null, handler.EventType, payload, DateTimeOffset.UtcNow);

        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.HandleAsync(message, CancellationToken.None));

        Assert.Equal("outbox.privacy_request_resolved_unreadable", thrown.Message);
        Assert.Empty(attempted);
    }

    [Fact]
    public async Task AnArrivalWithNoRequestId_IsRefusedByName()
    {
        var (request, _, _) = BuildNotifications();
        var handler = new DataExportRequestedNotificationHandler(
            request, AdminsAre(Guid.NewGuid()), NullLogger<DataExportRequestedNotificationHandler>.Instance);
        var payload = JsonSerializer.Serialize(new { ActorId = new { Value = Guid.NewGuid() } });
        var message = OutboxMessage.For(null, handler.EventType, payload, DateTimeOffset.UtcNow);

        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.HandleAsync(message, CancellationToken.None));

        Assert.Equal("outbox.privacy_request_unreadable", thrown.Message);
    }
}
