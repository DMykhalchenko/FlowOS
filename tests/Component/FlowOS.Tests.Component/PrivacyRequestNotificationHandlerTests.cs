using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.Taxonomy;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Privacy;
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
            ExplicitEmailOptIn.Preferences(),
            ExplicitEmailOptIn.PlatformPreferences(),
            Substitute.For<IQuietHoursRepository>(),
            Substitute.For<IDigestPreferenceRepository>(),
            Substitute.For<ITenantNotificationDefaultsRepository>(),
            TimeProvider.System);

        return (request, attempted, existing);
    }

    private static IPlatformAdminResolver AdminsAre(params Guid[] actorIds)
    {
        var resolver = Substitute.For<IPlatformAdminResolver>();
        resolver.ResolveAdminActorsAsync(Arg.Any<CancellationToken>())
            .Returns(actorIds.Select(id => new PlatformActorId(id)).ToList());
        return resolver;
    }

    // #3915 — the fan-out both the arrival handler and the sweep go through. The repository is a
    // substitute because these tests are about who gets told what; the stamp it writes has its own tests.
    private static PrivacyRequestAdminAlerter AnAlerter(
        RequestNotificationHandler request, IPlatformAdminResolver admins, IPrivacyRequestRepository? repository = null)
    {
        var store = repository ?? Substitute.For<IPrivacyRequestRepository>();
        return new(
            new PlatformAdminAlerter(request, admins, NullLogger<PlatformAdminAlerter>.Instance),
            new MarkPrivacyRequestAlertedHandler(store),
            new MarkPrivacyRequestEscalatedHandler(store));
    }

    // #3915 — the subject's address as of NOW. Null is the ordinary case for every handler that does not
    // capture it, and the case that must stay harmless for the one that does.
    private static IActorAddressResolver AddressIs(string? email = null)
    {
        var resolver = Substitute.For<IActorAddressResolver>();
        resolver.ResolveEmailAsync(Arg.Any<PlatformActorId>(), Arg.Any<CancellationToken>()).Returns(email);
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

    private static readonly DateTimeOffset RequestedAt = new(2026, 12, 1, 9, 0, 0, TimeSpan.Zero);

    private static OutboxMessage ARequestedMessage(Guid actorId, Guid requestId, PrivacyRequestType requestType) =>
        AnOutboxRowFor(requestType switch
        {
            PrivacyRequestType.DataExport => new DataExportRequested(new PlatformActorId(actorId), new PrivacyRequestId(requestId), RequestedAt),
            PrivacyRequestType.DataCorrection => new DataCorrectionRequested(new PlatformActorId(actorId), new PrivacyRequestId(requestId), RequestedAt),
            _ => (object)new AccountDeletionRequested(new PlatformActorId(actorId), new PrivacyRequestId(requestId), RequestedAt),
        });

    private static OutboxMessage ACompletedMessage(Guid actorId, Guid requestId, PrivacyRequestType requestType) =>
        AnOutboxRowFor(new PrivacyRequestCompleted(
            new PlatformActorId(actorId), new PrivacyRequestId(requestId), requestType,
            "operator@flowos.app", DateTimeOffset.UtcNow));

    private static OutboxMessage ACompletedMessage(
        Guid actorId, Guid requestId, PrivacyRequestType requestType, string resolvedBy) =>
        AnOutboxRowFor(new PrivacyRequestCompleted(
            new PlatformActorId(actorId), new PrivacyRequestId(requestId), requestType,
            resolvedBy, DateTimeOffset.UtcNow));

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
            AnAlerter(request, AdminsAre(firstAdmin, secondAdmin)), AddressIs());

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

    // #10541 (DEC-303 item 1) — a correction request reaches every administrator, on both channels, under the platform tenant, keyed by the request id.
    [Fact]
    public async Task CorrectionArrival_NotifiesEveryPlatformAdmin_OnBothChannels_AndNotTheSubject()
    {
        var (request, attempted, _) = BuildNotifications();
        var admin = Guid.NewGuid();
        var subject = Guid.NewGuid();
        var requestId = Guid.NewGuid();
        var handler = new DataCorrectionRequestedNotificationHandler(AnAlerter(request, AdminsAre(admin)), AddressIs());

        await handler.HandleAsync(ARequestedMessage(subject, requestId, PrivacyRequestType.DataCorrection), CancellationToken.None);

        Assert.Equal(2, attempted.Count);
        Assert.All(attempted, a => Assert.Equal($"actor:{admin}", a.RecipientRef));
        Assert.Contains(attempted, a => a.Channel == NotificationChannel.Email);
        Assert.Contains(attempted, a => a.Channel == NotificationChannel.InApp);
        Assert.All(attempted, a => Assert.Equal(PrivacyNotificationTemplateKeys.CorrectionRequested, a.TemplateKey));
        Assert.All(attempted, a => Assert.Equal(requestId.ToString(), a.CorrelationKey));
        Assert.All(attempted, a => Assert.Equal(TenantId.Platform, a.TenantId));
        Assert.Equal(typeof(DataCorrectionRequested).FullName, handler.EventType);
    }

    [Fact]
    public async Task Arrival_AddressesTheAdmins_NotTheSubject()
    {
        // The subject asked; the operators are told. Addressing the person who made the request would be
        // the same silence with extra steps.
        var (request, attempted, _) = BuildNotifications();
        var admin = Guid.NewGuid();
        var subject = Guid.NewGuid();
        var handler = new AccountDeletionRequestedNotificationHandler(AnAlerter(request, AdminsAre(admin)), AddressIs());

        await handler.HandleAsync(
            ARequestedMessage(subject, Guid.NewGuid(), PrivacyRequestType.AccountDeletion), CancellationToken.None);

        Assert.NotEmpty(attempted);
        Assert.DoesNotContain(attempted, a => a.RecipientRef == $"actor:{subject}");
        Assert.All(attempted, a => Assert.Equal($"actor:{admin}", a.RecipientRef));
        Assert.All(attempted, a => Assert.Equal(PrivacyNotificationTemplateKeys.DeletionRequested, a.TemplateKey));
    }

    // #5502 — the arrival alert used to carry no parameters at all (`parameters: null`, hardcoded), so
    // every downstream template — email and in-app alike — could only ever render its identity-free
    // fallback text. The requester's email, resolved as-of-now the same way the subject's OWN completion
    // notice already reads it, is what lets those templates stop saying «Хтось».
    [Fact]
    public async Task Arrival_CarriesTheRequestersEmail_WhenTheAccountStillResolves()
    {
        var (request, attempted, _) = BuildNotifications();
        var admin = Guid.NewGuid();
        var handler = new DataExportRequestedNotificationHandler(
            AnAlerter(request, AdminsAre(admin)), AddressIs("olena@example.com"));

        await handler.HandleAsync(
            ARequestedMessage(Guid.NewGuid(), Guid.NewGuid(), PrivacyRequestType.DataExport), CancellationToken.None);

        Assert.NotEmpty(attempted);
        Assert.All(attempted, a => Assert.Equal("olena@example.com", a.ParameterValues));
    }

    [Fact]
    public async Task Arrival_CarriesNoParameters_WhenTheAccountNoLongerResolves()
    {
        // Degrades exactly like every other resolver here: an absent address is not a reason to fail the
        // alert, only a reason for the template to fall back to its static, name-free text.
        var (request, attempted, _) = BuildNotifications();
        var admin = Guid.NewGuid();
        var handler = new DataExportRequestedNotificationHandler(AnAlerter(request, AdminsAre(admin)), AddressIs());

        await handler.HandleAsync(
            ARequestedMessage(Guid.NewGuid(), Guid.NewGuid(), PrivacyRequestType.DataExport), CancellationToken.None);

        Assert.NotEmpty(attempted);
        Assert.All(attempted, a => Assert.Equal(string.Empty, a.ParameterValues));
    }

    [Fact]
    public async Task Arrival_WithNoRoleHolders_RequestsNothingAndDoesNotThrow()
    {
        // An environment where nobody holds the role has nobody to tell. Retrying cannot grant it, so the
        // handler must complete — a throw here would jam the outbox row forever.
        var (request, attempted, _) = BuildNotifications();
        var handler = new DataExportRequestedNotificationHandler(AnAlerter(request, AdminsAre()), AddressIs());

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
        var handler = new DataExportRequestedNotificationHandler(AnAlerter(request, AdminsAre(admin)), AddressIs());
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
    [InlineData(PrivacyRequestType.DataCorrection, PrivacyNotificationTemplateKeys.CorrectionCompleted)]
    public async Task Completion_TellsTheSubject_WithTheTemplateForThatObligation(
        PrivacyRequestType requestType, string expectedTemplateKey)
    {
        var (request, attempted, _) = BuildNotifications();
        var subject = Guid.NewGuid();
        var requestId = Guid.NewGuid();
        var handler = new PrivacyRequestCompletedNotificationHandler(
            request, AddressIs(), NullLogger<PrivacyRequestCompletedNotificationHandler>.Instance);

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
    [InlineData(PrivacyRequestType.DataCorrection, PrivacyNotificationTemplateKeys.CorrectionRejected)]
    public async Task Rejection_TellsTheSubject_AndCarriesNothingOfTheOperatorsReason(
        PrivacyRequestType requestType, string expectedTemplateKey)
    {
        const string reason = "dup req — see ticket 41, told them by phone";
        var (request, attempted, _) = BuildNotifications();
        var subject = Guid.NewGuid();
        var handler = new PrivacyRequestRejectedNotificationHandler(
            request, AddressIs(), NullLogger<PrivacyRequestRejectedNotificationHandler>.Instance);

        await handler.HandleAsync(
            ARejectedMessage(subject, Guid.NewGuid(), requestType, reason), CancellationToken.None);

        Assert.Equal(2, attempted.Count);
        Assert.All(attempted, a => Assert.Equal($"actor:{subject}", a.RecipientRef));
        Assert.All(attempted, a => Assert.Equal(expectedTemplateKey, a.TemplateKey));

        // The operator's note is an internal audit record in working shorthand (#3860). The message the
        // person reads is the localized template and nothing else, so the request must carry no parameters
        // at all — which is what makes the reason structurally unable to reach them. The in-app card only knows where it opens.
        EmailBareInAppOpensPrivacy(attempted);
    }

    private static readonly DateTimeOffset WithdrawnAt = new(2026, 12, 11, 9, 0, 0, TimeSpan.Zero);

    private static OutboxMessage ACancelledMessage(Guid actorId, Guid requestId) =>
        AnOutboxRowFor(new PrivacyRequestCancelled(
            new PlatformActorId(actorId), new PrivacyRequestId(requestId), WithdrawnAt));

    // DEC-326 / DEC-339 item 3 (#7628) — the person withdrew their own deletion request and is told it is withdrawn, on both channels, with nothing else in the message.
    [Fact]
    public async Task Withdrawal_TellsTheSubject_OnEmailAndInApp()
    {
        var (request, attempted, _) = BuildNotifications();
        var subject = Guid.NewGuid();
        var requestId = Guid.NewGuid();
        var handler = new PrivacyRequestCancelledNotificationHandler(
            request, NullLogger<PrivacyRequestCancelledNotificationHandler>.Instance);

        await handler.HandleAsync(ACancelledMessage(subject, requestId), CancellationToken.None);

        Assert.Equal(
            new[] { NotificationChannel.Email, NotificationChannel.InApp }.Order(),
            attempted.Select(a => a.Channel).Order());
        Assert.All(attempted, a => Assert.Equal($"actor:{subject}", a.RecipientRef));
        Assert.All(attempted, a => Assert.Equal(PrivacyNotificationTemplateKeys.DeletionCancelled, a.TemplateKey));
        Assert.All(attempted, a => Assert.Equal(requestId.ToString(), a.CorrelationKey));
        Assert.All(attempted, a => Assert.Equal(TenantId.Platform, a.TenantId));
    }

    [Fact]
    public async Task Withdrawal_Replay_AddsNoSecondNotification()
    {
        var (request, attempted, _) = BuildNotifications();
        var handler = new PrivacyRequestCancelledNotificationHandler(
            request, NullLogger<PrivacyRequestCancelledNotificationHandler>.Instance);
        var message = ACancelledMessage(Guid.NewGuid(), Guid.NewGuid());

        await handler.HandleAsync(message, CancellationToken.None);
        await handler.HandleAsync(message, CancellationToken.None);

        Assert.Equal(2, attempted.Distinct().Count());
    }

    [Fact]
    public async Task Withdrawal_WithoutAnActor_IsRefused_NotSilentlySkipped()
    {
        var (request, attempted, _) = BuildNotifications();
        var handler = new PrivacyRequestCancelledNotificationHandler(
            request, NullLogger<PrivacyRequestCancelledNotificationHandler>.Instance);
        var unreadable = OutboxMessage.For(
            null, typeof(PrivacyRequestCancelled).FullName!, "{}", WithdrawnAt);

        await Assert.ThrowsAsync<InvalidOperationException>(() => handler.HandleAsync(unreadable, CancellationToken.None));

        Assert.Empty(attempted);
    }

    [Fact]
    public async Task Resolution_Replay_AddsNoSecondNotification()
    {
        var (request, attempted, _) = BuildNotifications();
        var handler = new PrivacyRequestCompletedNotificationHandler(
            request, AddressIs(), NullLogger<PrivacyRequestCompletedNotificationHandler>.Instance);
        var message = ACompletedMessage(Guid.NewGuid(), Guid.NewGuid(), PrivacyRequestType.DataExport);

        await handler.HandleAsync(message, CancellationToken.None);
        await handler.HandleAsync(message, CancellationToken.None);

        Assert.Equal(2, attempted.Distinct().Count());
    }

    // #4619 — the automated export path completes the request ITSELF, after sending the person the
    // message that carries their archive. A second «ваш запит виконано» a minute later tells them
    // nothing new, so this handler is silent for that resolver and only for it.
    [Fact]
    public async Task AnExportTheMachineCompleted_SendsNothing_BecauseTheLinkAlreadyWent()
    {
        var (request, attempted, _) = BuildNotifications();
        var handler = new PrivacyRequestCompletedNotificationHandler(
            request, AddressIs(), NullLogger<PrivacyRequestCompletedNotificationHandler>.Instance);

        await handler.HandleAsync(
            ACompletedMessage(Guid.NewGuid(), Guid.NewGuid(), PrivacyRequestType.DataExport, "system:data-export"),
            CancellationToken.None);

        Assert.Empty(attempted);
    }

    // The control, and the one that matters: an OPERATOR completing the same request by hand is the
    // fallback path — whenever assembly or delivery failed — and that person must still be told. Without
    // this, "sends nothing" passes equally for a handler that has stopped sending anything at all.
    [Fact]
    public async Task AnExportAnOperatorCompleted_StillTellsTheSubject()
    {
        var (request, attempted, _) = BuildNotifications();
        var handler = new PrivacyRequestCompletedNotificationHandler(
            request, AddressIs(), NullLogger<PrivacyRequestCompletedNotificationHandler>.Instance);

        await handler.HandleAsync(
            ACompletedMessage(Guid.NewGuid(), Guid.NewGuid(), PrivacyRequestType.DataExport, "operator@flowos.app"),
            CancellationToken.None);

        Assert.Equal(2, attempted.Count);
        Assert.All(attempted, a => Assert.Equal(PrivacyNotificationTemplateKeys.ExportCompleted, a.TemplateKey));
    }

    // A DELETION the machine could never complete — there is no automated deletion path — but the
    // suppression is written as a switch arm on the export branch only, and an arm is exactly the kind of
    // thing a later edit widens by accident.
    [Fact]
    public async Task ADeletionResolvedByASystemName_IsStillAnnounced()
    {
        var (request, attempted, _) = BuildNotifications();
        var handler = new PrivacyRequestCompletedNotificationHandler(
            request, AddressIs(), NullLogger<PrivacyRequestCompletedNotificationHandler>.Instance);

        await handler.HandleAsync(
            ACompletedMessage(Guid.NewGuid(), Guid.NewGuid(), PrivacyRequestType.AccountDeletion, "system:data-export"),
            CancellationToken.None);

        Assert.Equal(2, attempted.Count);
        Assert.All(attempted, a => Assert.Equal(PrivacyNotificationTemplateKeys.DeletionCompleted, a.TemplateKey));
    }

    [Fact]
    public async Task ACompletedDeletion_CarriesTheSubjectsAddressAsOfNow()
    {
        // #3915 — erasure is carried out by a human, out of band. If the account goes first, the address
        // this notification would be sent to no longer exists at send time, and the person who asked to
        // be forgotten is never told they were. Reading it HERE is the only moment it is certain to be
        // there; the row drops it again as soon as delivery ends.
        var (request, attempted, _) = BuildNotifications();
        var handler = new PrivacyRequestCompletedNotificationHandler(
            request, AddressIs("olena@example.com"), NullLogger<PrivacyRequestCompletedNotificationHandler>.Instance);

        await handler.HandleAsync(
            ACompletedMessage(Guid.NewGuid(), Guid.NewGuid(), PrivacyRequestType.AccountDeletion), CancellationToken.None);

        // The EMAIL leg carries it and the in-app leg does not: an in-app row has no address to deliver
        // to, and — the load-bearing half — it is marked Sent inside Create() rather than through
        // MarkSent, so the scrub that bounds this copy to the delivery window would never run on it.
        var email = Assert.Single(attempted, a => a.Channel == NotificationChannel.Email);
        var inApp = Assert.Single(attempted, a => a.Channel == NotificationChannel.InApp);
        Assert.Equal("olena@example.com", email.ParameterValues);
        Assert.Equal(string.Empty, inApp.ParameterValues);
    }

    [Theory]
    [InlineData(PrivacyRequestType.DataExport)]
    public async Task ACompletedExport_CarriesNoAddress(PrivacyRequestType requestType)
    {
        // The narrow half of the ruling. Nothing was deleted, so the account is still there and a
        // send-time lookup is the better read — it is the CURRENT one. A copy kept here would be personal
        // data held for no reason, which is the objection the capture has to answer everywhere it applies.
        var (request, attempted, _) = BuildNotifications();
        var handler = new PrivacyRequestCompletedNotificationHandler(
            request, AddressIs("olena@example.com"), NullLogger<PrivacyRequestCompletedNotificationHandler>.Instance);

        await handler.HandleAsync(
            ACompletedMessage(Guid.NewGuid(), Guid.NewGuid(), requestType), CancellationToken.None);

        Assert.NotEmpty(attempted);
        EmailBareInAppOpensPrivacy(attempted);
    }

    [Fact]
    public async Task ARejectedDeletion_CarriesNoAddress()
    {
        // A refusal means nothing was deleted, so the account this would be read from is still there.
        var (request, attempted, _) = BuildNotifications();
        var handler = new PrivacyRequestRejectedNotificationHandler(
            request, AddressIs("olena@example.com"), NullLogger<PrivacyRequestRejectedNotificationHandler>.Instance);

        await handler.HandleAsync(
            ARejectedMessage(Guid.NewGuid(), Guid.NewGuid(), PrivacyRequestType.AccountDeletion, "no"), CancellationToken.None);

        Assert.NotEmpty(attempted);
        EmailBareInAppOpensPrivacy(attempted);
    }

    [Fact]
    public async Task ACompletedDeletion_ForASubjectWithNoAddress_StillNotifies()
    {
        // Nothing to capture is not a reason to send nothing: the in-app record is still written, and the
        // email leg fails exactly as it did before — recipient_has_no_email, with a reason on the row.
        var (request, attempted, _) = BuildNotifications();
        var handler = new PrivacyRequestCompletedNotificationHandler(
            request, AddressIs(null), NullLogger<PrivacyRequestCompletedNotificationHandler>.Instance);

        await handler.HandleAsync(
            ACompletedMessage(Guid.NewGuid(), Guid.NewGuid(), PrivacyRequestType.AccountDeletion), CancellationToken.None);

        Assert.Equal(2, attempted.Count);
        Assert.All(attempted, a => Assert.Equal(string.Empty, a.ParameterValues));
    }

    [Fact]
    public async Task NoInAppNotificationEverCarriesACapturedAddress()
    {
        // An in-app row is Sent from birth, so ForgetRecipientAddress never runs on it — a capture that
        // landed there would outlive the delivery window it is supposed to be bounded by, permanently,
        // on the one message whose subject asked to be erased.
        var (request, attempted, _) = BuildNotifications();
        var handler = new PrivacyRequestCompletedNotificationHandler(
            request, AddressIs("olena@example.com"), NullLogger<PrivacyRequestCompletedNotificationHandler>.Instance);

        foreach (var requestType in new[] { PrivacyRequestType.AccountDeletion, PrivacyRequestType.DataExport })
        {
            await handler.HandleAsync(
                ACompletedMessage(Guid.NewGuid(), Guid.NewGuid(), requestType), CancellationToken.None);
        }

        // The completed export's card opens «Приватність» (#12191); the completed deletion's opens nothing, the account is gone.
        var cards = attempted.Where(a => a.Channel == NotificationChannel.InApp).ToList();
        Assert.Equal(2, cards.Count);
        Assert.All(cards, a => Assert.DoesNotContain("olena", a.ParameterValues, StringComparison.Ordinal));
        Assert.Equal(string.Empty, Assert.Single(cards, a => a.TemplateKey == PrivacyNotificationTemplateKeys.DeletionCompleted).ParameterValues);
        Assert.Equal("/settings?active=privacy", Assert.Single(cards, a => a.TemplateKey == PrivacyNotificationTemplateKeys.ExportCompleted).ParameterValues);
    }

    // #12191 — an in-app privacy card opens «Приватність» and carries nothing else; the e-mail row carries no route.
    private static void EmailBareInAppOpensPrivacy(IEnumerable<Attempt> attempted)
    {
        Assert.All(attempted, a => Assert.Equal(a.Channel == NotificationChannel.InApp ? "/settings?active=privacy" : string.Empty, a.ParameterValues));
    }

    [Fact]
    public async Task Arrival_StampsTheRequest_OnlyWhenSomebodyWasActuallyTold()
    {
        // #3915 — the stamp records the OUTCOME, not the attempt. Recording the attempt would mark a
        // request "told" whose alert reached an empty room, and the sweep would then never bring it back.
        var (request, _, _) = BuildNotifications();
        var subject = new PlatformActorId(Guid.NewGuid());
        var told = PrivacyRequest.Request(subject, PrivacyRequestType.DataExport, DateTimeOffset.UtcNow);
        var untold = PrivacyRequest.Request(subject, PrivacyRequestType.DataExport, DateTimeOffset.UtcNow);

        await new DataExportRequestedNotificationHandler(
                AnAlerter(request, AdminsAre(Guid.NewGuid()), RepositoryHolding(told)), AddressIs())
            .HandleAsync(ARequestedMessage(subject.Value, told.Id.Value, PrivacyRequestType.DataExport), CancellationToken.None);

        await new DataExportRequestedNotificationHandler(
                AnAlerter(request, AdminsAre(), RepositoryHolding(untold)), AddressIs())
            .HandleAsync(ARequestedMessage(subject.Value, untold.Id.Value, PrivacyRequestType.DataExport), CancellationToken.None);

        Assert.NotNull(told.AdministratorsAlertedAtUtc);
        Assert.Null(untold.AdministratorsAlertedAtUtc);
    }

    private static IPrivacyRequestRepository RepositoryHolding(params PrivacyRequest[] requests)
    {
        var repository = Substitute.For<IPrivacyRequestRepository>();
        repository.FindByIdAsync(Arg.Any<PrivacyRequestId>(), Arg.Any<CancellationToken>())
            .Returns(ci => Task.FromResult(requests.FirstOrDefault(r => r.Id == ci.ArgAt<PrivacyRequestId>(0))));
        return repository;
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
            new DataExportRequestedNotificationHandler(AnAlerter(request, admins), AddressIs()).EventType);
        Assert.Equal(
            typeof(AccountDeletionRequested).FullName,
            new AccountDeletionRequestedNotificationHandler(AnAlerter(request, admins), AddressIs()).EventType);
        Assert.Equal(
            typeof(PrivacyRequestCompleted).FullName,
            new PrivacyRequestCompletedNotificationHandler(request, AddressIs(), NullLogger<PrivacyRequestCompletedNotificationHandler>.Instance).EventType);
        Assert.Equal(
            typeof(PrivacyRequestRejected).FullName,
            new PrivacyRequestRejectedNotificationHandler(request, AddressIs(), NullLogger<PrivacyRequestRejectedNotificationHandler>.Instance).EventType);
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
            request, AddressIs(), NullLogger<PrivacyRequestCompletedNotificationHandler>.Instance);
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
            request, AddressIs(), NullLogger<PrivacyRequestCompletedNotificationHandler>.Instance);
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
        var handler = new DataExportRequestedNotificationHandler(AnAlerter(request, AdminsAre(Guid.NewGuid())), AddressIs());
        var payload = JsonSerializer.Serialize(new { ActorId = new { Value = Guid.NewGuid() } });
        var message = OutboxMessage.For(null, handler.EventType, payload, DateTimeOffset.UtcNow);

        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.HandleAsync(message, CancellationToken.None));

        Assert.Equal("outbox.privacy_request_unreadable", thrown.Message);
    }
}
