// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Modules.ContentHub.Domain.Events;
using FlowOS.Modules.ContentHub.Domain.ValueObjects;
using FlowOS.Modules.DeveloperPlatform.Domain.Apps;
using FlowOS.Modules.DeveloperPlatform.Domain.Misconduct;
using FlowOS.Modules.DeveloperPlatform.Domain.Accounts;
using FlowOS.Modules.DeveloperPlatform.Domain.Events;
using FlowOS.Modules.Notifications.Domain.Events;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Domain.Audit;
using FlowOS.Modules.Practitioner.Domain.Events;
using FlowOS.Modules.Practitioner.Domain.ValueObjects;
using FlowOS.Modules.Telegram.Domain.Events;
using FlowOS.Web.Audit;
using Xunit;

namespace FlowOS.Tests.Component;

/// <summary>
/// #5971 — the cross-module half of the operator audit trail, driven the way the outbox drives it: the REAL
/// event, serialized by the same call the interceptor uses, handed to the handler as an <see cref="OutboxMessage"/>.
/// The payload shape is the risk — System.Text.Json writes a value-object id as {"Value": guid}, and a handler
/// that read it as a bare Guid would find nothing and, in production, silently write no entries at all.
/// </summary>
public sealed class OperatorAuditBridgeHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 9, 21, 12, 0, 0, TimeSpan.Zero);
    private static readonly PlatformActorId Operator = PlatformActorId.New();

    private readonly RecordingAuditRepository _repository = new();

    private LegalDocumentPublishedAuditHandler LegalHandler() => new(new OperatorAuditTrail(_repository));

    private OwnDisciplineTakenDownAuditHandler OwnDisciplineHandler() => new(new OperatorAuditTrail(_repository));

    private PlatformTelegramBindingRevokedAuditHandler TelegramRevokeHandler() => new(new OperatorAuditTrail(_repository));

    private static OutboxMessage Message(object domainEvent)
        => OutboxMessage.For(
            tenantId: null, domainEvent.GetType().FullName!, JsonSerializer.Serialize(domainEvent, domainEvent.GetType()), Now);

    [Fact]
    public async Task ALegalPublish_ByAnOperator_WritesOneEntry_AttributedToThem()
    {
        var document = new LegalDocumentId(Guid.NewGuid());
        var message = Message(new LegalDocumentPublished(document, LegalDocumentKind.TermsOfService, DocumentVersion.Initial, Now, Now, Operator));

        await LegalHandler().HandleAsync(message, default);

        var entry = Assert.Single(_repository.Entries);
        Assert.Equal(Operator, entry.ActorId);
        Assert.Equal(OperatorAuditActions.LegalPublish, entry.Action);
        Assert.Equal(OperatorAuditSubjectKind.LegalDocument, entry.SubjectKind);
        Assert.Equal(document.Value, entry.SubjectId);
        Assert.Equal(message.Id, entry.SourceEventId);
    }

    // DEC-306 (#7560): the reason the operator gave reaches the entry.
    [Fact]
    public async Task ALegalPublish_CarriesTheOperatorsReasonToTheEntry()
    {
        var message = Message(new LegalDocumentPublished(
            new LegalDocumentId(Guid.NewGuid()), LegalDocumentKind.TermsOfService, DocumentVersion.Initial, Now, Now, Operator, "Updated the receipt retention"));

        await LegalHandler().HandleAsync(message, default);

        Assert.Equal("Updated the receipt retention", Assert.Single(_repository.Entries).Reason);
    }

    [Fact]
    public async Task ARedeliveredLegalPublish_WritesOneEntry_NotTwo()
    {
        var message = Message(new LegalDocumentPublished(
            new LegalDocumentId(Guid.NewGuid()), LegalDocumentKind.TermsOfService, DocumentVersion.Initial, Now, Now, Operator));

        await LegalHandler().HandleAsync(message, default);
        await LegalHandler().HandleAsync(message, default);

        Assert.Single(_repository.Entries);
    }

    [Fact]
    public async Task ASystemPublish_WithNoOperator_WritesNoEntry()
    {
        // LegalDocumentSeeder publishes the platform's own baseline documents at startup: not an operator action.
        var message = Message(new LegalDocumentPublished(
            new LegalDocumentId(Guid.NewGuid()), LegalDocumentKind.TermsOfService, DocumentVersion.Initial, Now, Now));

        await LegalHandler().HandleAsync(message, default);

        Assert.Empty(_repository.Entries);
    }

    [Fact]
    public async Task AnOwnDisciplineTakeDown_IsRecordedAgainstThePerson_WithTheDisciplineAndTheReason()
    {
        var teacher = PlatformActorId.New();
        var message = Message(new OwnDisciplineTakenDown(
            teacher, PractitionerProfileId.From(Guid.NewGuid()), "Акройога для пар", "Назва — реклама з телефоном", Now, Operator));

        await OwnDisciplineHandler().HandleAsync(message, default);

        var entry = Assert.Single(_repository.Entries);
        Assert.Equal(Operator, entry.ActorId);
        Assert.Equal(OperatorAuditActions.PractitionersOwnDisciplineTakedown, entry.Action);
        Assert.Equal(OperatorAuditSubjectKind.Practitioner, entry.SubjectKind);
        Assert.Equal(teacher.Value, entry.SubjectId);
        Assert.Equal("«Акройога для пар»: Назва — реклама з телефоном", entry.Reason);
        Assert.Equal(message.Id, entry.SourceEventId);
    }

    [Fact]
    public async Task ADeveloperSuspension_ByAnOperator_IsRecordedAgainstTheDeveloper_AndTheirOwnIsNot()
    {
        var developer = DeveloperAccount.Register(PlatformActorId.New(), "Студія Код", Now);
        developer.SuspendSelf(Now);
        developer.SuspendForAbuse(DeveloperSuspensionKind.Security, "Ключ у відкритому репозиторії", Operator, Now);
        var handler = new DeveloperSuspendedAuditHandler(new OperatorAuditTrail(_repository));

        foreach (var raised in developer.DomainEvents.OfType<DeveloperAccountSuspended>())
            await handler.HandleAsync(Message(raised), default);

        var entry = Assert.Single(_repository.Entries);
        Assert.Equal(
            (Operator, OperatorAuditActions.DevelopersSuspend, OperatorAuditSubjectKind.Developer, developer.Id.Value, "Ключ у відкритому репозиторії"),
            (entry.ActorId, entry.Action, entry.SubjectKind!.Value, entry.SubjectId!.Value, entry.Reason));
    }

    [Fact]
    public async Task ADeveloperVerificationAndReinstatement_CarryTheOperatorsReason()
    {
        var developer = DeveloperAccount.Register(PlatformActorId.New(), "Студія Код", Now);
        developer.Verify(Operator, "перевірили сайт", Now);
        developer.SuspendForAbuse(DeveloperSuspensionKind.Complaint, "скарги", Operator, Now);
        developer.ReinstateByOperator(Operator, "виправлено", Now);
        var trail = new OperatorAuditTrail(_repository);

        await new DeveloperVerifiedAuditHandler(trail).HandleAsync(Message(developer.DomainEvents.OfType<DeveloperAccountVerified>().Single()), default);
        await new DeveloperReinstatedAuditHandler(trail).HandleAsync(Message(developer.DomainEvents.OfType<DeveloperAccountReinstated>().Single()), default);

        Assert.Equal(
            [(OperatorAuditActions.DevelopersVerify, "перевірили сайт"), (OperatorAuditActions.DevelopersReinstate, "виправлено")],
            _repository.Entries.Select(e => (e.Action, e.Reason!)));
    }

    [Fact]
    public async Task ADecisionOnAnAppVersion_IsRecordedAgainstTheApp_WithItsReason()
    {
        var app = Guid.NewGuid();
        var trail = new OperatorAuditTrail(_repository);

        await new AppVersionApprovedAuditHandler(trail).HandleAsync(Message(new AppSubmissionApproved(new AppRegistrationId(app), PlatformActorId.New(), 2, Operator, "потрібен друк", Now)), default);
        await new AppVersionRejectedAuditHandler(trail).HandleAsync(Message(new AppSubmissionRejected(new AppRegistrationId(app), PlatformActorId.New(), 3, Operator, "забагато доступу", Now)), default);

        Assert.Equal(
            [(OperatorAuditActions.AppsVersionApprove, OperatorAuditSubjectKind.App, app, "потрібен друк"), (OperatorAuditActions.AppsVersionReject, OperatorAuditSubjectKind.App, app, "забагато доступу")],
            _repository.Entries.Select(e => (e.Action, e.SubjectKind!.Value, e.SubjectId!.Value, e.Reason!)));
    }

    [Fact]
    public async Task AReportAndItsDecision_AreRecordedAgainstTheApp_WithTheirReason()
    {
        var app = new AppRegistrationId(Guid.NewGuid());
        var trail = new OperatorAuditTrail(_repository);
        var report = new AppMisconductReportId(Guid.NewGuid());
        var outcome = new AppMisconductOutcomeId(Guid.NewGuid());

        await new AppSecurityReportAuditHandler(trail).HandleAsync(Message(new AppMisconductSecurityReported(report, app, Operator, "ключ відкритий", Now)), default);
        await new AppComplaintFiledAuditHandler(trail).HandleAsync(Message(new AppMisconductComplaintFiled(report, app, Operator, "листи", Now)), default);
        await new AppReportClosedAuditHandler(trail).HandleAsync(Message(new AppMisconductClosedWithoutRevoke(outcome, app, AppMisconductDecision.Dismissed, Operator, "не підтвердилось", Now)), default);
        await new AppReportClosedAuditHandler(trail).HandleAsync(Message(new AppMisconductClosedWithoutRevoke(outcome, app, AppMisconductDecision.Cleared, Operator, "виправлено", Now)), default);
        await new AppReportRevokedAuditHandler(trail).HandleAsync(Message(new AppMisconductRevocationDecided(outcome, app, Operator, "порушення", Now)), default);

        Assert.Equal(
            [(OperatorAuditActions.AppsReportFile, "ключ відкритий"), (OperatorAuditActions.AppsReportFile, "листи"),
                (OperatorAuditActions.AppsReportDismiss, "не підтвердилось"), (OperatorAuditActions.AppsReportClear, "виправлено"),
                (OperatorAuditActions.AppsReportRevoke, "порушення")],
            _repository.Entries.Select(e => (e.Action, e.Reason!)));
        Assert.All(_repository.Entries, e => Assert.Equal((OperatorAuditSubjectKind.App, app.Value), (e.SubjectKind!.Value, e.SubjectId!.Value)));
    }

    [Fact]
    public async Task AnUnreadablePayload_Throws_SoTheDrainCanSeeItAndRetry()
    {
        var message = OutboxMessage.For(null, typeof(LegalDocumentPublished).FullName!, "{}", Now);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => LegalHandler().HandleAsync(message, default));

        Assert.Equal("outbox.operator_audit_event_unreadable", ex.Message);
    }

    [Fact]
    public async Task ATelegramBindingRevoke_ByAnOperator_IsRecordedAgainstTheAccount_WithTheReason()
    {
        var account = PlatformActorId.New();
        var message = Message(new PlatformTelegramBindingRevoked(account, 552210001L, "duplicate, DEC-136 repair", Operator, Now));

        await TelegramRevokeHandler().HandleAsync(message, default);

        var entry = Assert.Single(_repository.Entries);
        Assert.Equal(Operator, entry.ActorId);
        Assert.Equal(OperatorAuditActions.UsersTelegramRevoke, entry.Action);
        Assert.Equal(OperatorAuditSubjectKind.User, entry.SubjectKind);
        Assert.Equal(account.Value, entry.SubjectId);
        Assert.Equal("duplicate, DEC-136 repair", entry.Reason);
    }

    [Fact]
    public void EachHandlerReadsExactlyTheEventItIsNamedFor()
    {
        Assert.Equal(typeof(LegalDocumentPublished).FullName, LegalHandler().EventType);
        Assert.Equal(typeof(PlatformTelegramBindingRevoked).FullName, TelegramRevokeHandler().EventType);
    }

    // DEC-305 / DEC-306 (#7559): «Повторити зараз» and «Відкинути» reach the trail against the delivery, with the reason.
    [Fact]
    public async Task ANotificationRetry_ByAnOperator_IsRecordedAgainstTheDelivery_WithTheReason()
    {
        var id = new NotificationId(Guid.NewGuid());
        var message = Message(new NotificationRetriedByOperator(null, id, NotificationChannel.Telegram, Operator, "Бот перепідключено", Now));

        await new NotificationRetriedByOperatorAuditHandler(new OperatorAuditTrail(_repository)).HandleAsync(message, default);

        var entry = Assert.Single(_repository.Entries);
        Assert.Equal(Operator, entry.ActorId);
        Assert.Equal(OperatorAuditActions.NotificationRetry, entry.Action);
        Assert.Equal(OperatorAuditSubjectKind.NotificationRequest, entry.SubjectKind);
        Assert.Equal(id.Value, entry.SubjectId);
        Assert.Equal("Бот перепідключено", entry.Reason);
    }

    [Fact]
    public async Task ANotificationDiscard_ByAnOperator_IsRecordedAgainstTheDelivery_WithTheReason()
    {
        var id = new NotificationId(Guid.NewGuid());
        var message = Message(new NotificationDiscardedByOperator(null, id, NotificationChannel.Email, Operator, "Скринька не існує", Now));

        await new NotificationDiscardedByOperatorAuditHandler(new OperatorAuditTrail(_repository)).HandleAsync(message, default);

        var entry = Assert.Single(_repository.Entries);
        Assert.Equal(OperatorAuditActions.NotificationDiscard, entry.Action);
        Assert.Equal(OperatorAuditSubjectKind.NotificationRequest, entry.SubjectKind);
        Assert.Equal(id.Value, entry.SubjectId);
        Assert.Equal("Скринька не існує", entry.Reason);
    }

    private sealed class RecordingAuditRepository : IOperatorAuditRepository
    {
        public List<OperatorAuditEntry> Entries { get; } = [];

        public void Add(OperatorAuditEntry entry) => Entries.Add(entry);

        public Task SaveChangesAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<bool> ExistsForSourceEventAsync(Guid sourceEventId, CancellationToken cancellationToken)
            => Task.FromResult(Entries.Any(e => e.SourceEventId == sourceEventId));

        public Task<IReadOnlyList<OperatorAuditEntry>> ListAsync(
            OperatorAuditFilter filter, int skip, int take, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<OperatorAuditEntry>>([]);

        public Task<int> DeleteOlderThanAsync(DateTimeOffset cutoff, CancellationToken cancellationToken) => Task.FromResult(0);
    }
}
