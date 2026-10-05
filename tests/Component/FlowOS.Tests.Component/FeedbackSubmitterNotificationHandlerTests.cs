using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.Entities;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Platform.Application.Feedback;
using FlowOS.Modules.Platform.Domain.Feedback;
using FlowOS.Web.Platform;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using System.Text.Json;
using Xunit;

namespace FlowOS.Tests.Component;

// #6977 — the SUBMITTER-facing feedback status notifications. These reach the one person who wrote the
// feedback and opted in (FeedbackSubmission.SubmittedBy, DEC-160), in-app only, never the admin roster — the
// mirror side of FeedbackSubmissionNotificationHandlerTests. The cross-cutting behaviour under test:
// an opt-in submission notifies its actor; an anonymous/did-not-opt-in one does nothing and does not throw;
// the terminal (resolved-without-issue) handler clears SubmittedBy only after the notification is accepted.
public sealed class FeedbackSubmitterNotificationHandlerTests
{
    private sealed record Attempt(string RecipientRef, string TemplateKey, string CorrelationKey, NotificationChannel Channel);

    private static (List<Attempt> Attempted, FeedbackSubmitterNotifier Notifier) BuildNotifier()
    {
        var attempted = new List<Attempt>();
        var existing = new HashSet<string>(StringComparer.Ordinal);

        var notifications = Substitute.For<INotificationRepository>();
        notifications.TryAddAsync(Arg.Any<NotificationRequest>(), Arg.Any<CancellationToken>())
            .Returns(ci =>
            {
                var n = ci.ArgAt<NotificationRequest>(0);
                var accepted = existing.Add($"{n.TenantId}|{n.RecipientRef}|{n.CorrelationKey}|{n.Channel}|{n.TemplateKey}");
                if (accepted)
                    attempted.Add(new Attempt(n.RecipientRef, n.TemplateKey, n.CorrelationKey, n.Channel));
                return Task.FromResult(accepted);
            });

        var requestNotification = new RequestNotificationHandler(
            notifications,
            Substitute.For<INotificationPreferenceRepository>(),
            Substitute.For<IPlatformNotificationPreferenceRepository>(),
            Substitute.For<IQuietHoursRepository>(),
            Substitute.For<IDigestPreferenceRepository>(),
            Substitute.For<ITenantNotificationDefaultsRepository>(),
            TimeProvider.System);

        return (attempted, new FeedbackSubmitterNotifier(requestNotification, NullLogger<FeedbackSubmitterNotifier>.Instance));
    }

    private static OutboxMessage Message(string eventType, Guid submissionId, Guid? submittedBy) =>
        OutboxMessage.For(
            null,
            eventType,
            JsonSerializer.Serialize(new
            {
                SubmissionId = new { Value = submissionId },
                SubmittedBy = submittedBy is null ? null : new { Value = submittedBy.Value },
            }),
            DateTimeOffset.UtcNow);

    [Fact]
    public async Task Received_OptInSubmitter_NotifiesTheActorInApp()
    {
        var (attempted, notifier) = BuildNotifier();
        var submission = Guid.NewGuid();
        var submitter = Guid.NewGuid();
        var handler = new FeedbackReceivedSubmitterNotificationHandler(notifier);

        await handler.HandleAsync(
            Message("FlowOS.Modules.Platform.Domain.Feedback.FeedbackSubmissionCaptured", submission, submitter),
            CancellationToken.None);

        var attempt = Assert.Single(attempted);
        Assert.Equal($"actor:{submitter}", attempt.RecipientRef);
        Assert.Equal(NotificationChannel.InApp, attempt.Channel);
        Assert.Equal("platform.feedback_received", attempt.TemplateKey);
        Assert.Equal(submission.ToString(), attempt.CorrelationKey);
    }

    [Fact]
    public async Task Received_AnonymousSubmission_NotifiesNobody_WithoutThrowing()
    {
        var (attempted, notifier) = BuildNotifier();
        var handler = new FeedbackReceivedSubmitterNotificationHandler(notifier);

        await handler.HandleAsync(
            Message("FlowOS.Modules.Platform.Domain.Feedback.FeedbackSubmissionCaptured", Guid.NewGuid(), submittedBy: null),
            CancellationToken.None);

        Assert.Empty(attempted);
    }

    [Fact]
    public async Task Started_OptInSubmitter_NotifiesWithTheInProgressKey()
    {
        var (attempted, notifier) = BuildNotifier();
        var submitter = Guid.NewGuid();
        var handler = new FeedbackStartedSubmitterNotificationHandler(notifier);

        await handler.HandleAsync(
            Message("FlowOS.Modules.Platform.Domain.Feedback.FeedbackSubmissionStarted", Guid.NewGuid(), submitter),
            CancellationToken.None);

        Assert.Equal("platform.feedback_in_progress", Assert.Single(attempted).TemplateKey);
    }

    [Fact]
    public async Task IssueLinked_OptInSubmitter_NotifiesWithTheIssueCreatedKey()
    {
        var (attempted, notifier) = BuildNotifier();
        var submitter = Guid.NewGuid();
        var handler = new FeedbackIssueLinkedSubmitterNotificationHandler(notifier);

        await handler.HandleAsync(
            Message("FlowOS.Modules.Platform.Domain.Feedback.FeedbackIssueLinked", Guid.NewGuid(), submitter),
            CancellationToken.None);

        Assert.Equal("platform.feedback_issue_created", Assert.Single(attempted).TemplateKey);
    }

    [Fact]
    public async Task Resolved_OptInSubmitter_NotifiesWithReviewedKey_AndClearsSubmittedBy()
    {
        var (attempted, notifier) = BuildNotifier();
        var submitter = PlatformActorId.New();
        var submission = FeedbackSubmission.Capture("M", "you@example.com", "msg", null, DateTimeOffset.UtcNow, submitter);

        var repo = Substitute.For<IFeedbackSubmissionRepository>();
        repo.FindByIdAsync(submission.Id, Arg.Any<CancellationToken>()).Returns(submission);
        var markNotified = new MarkFeedbackSubmitterNotifiedHandler(repo);

        var handler = new FeedbackResolvedSubmitterNotificationHandler(notifier, markNotified);

        await handler.HandleAsync(
            Message("FlowOS.Modules.Platform.Domain.Feedback.FeedbackSubmissionResolvedWithoutIssue",
                submission.Id.Value, submitter.Value),
            CancellationToken.None);

        Assert.Equal("platform.feedback_reviewed", Assert.Single(attempted).TemplateKey);
        // Delivery-confirmed clear (AC4): the id is gone, and the clear went through the aggregate + the repo.
        Assert.Null(submission.SubmittedBy);
        await repo.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Resolved_AnonymousSubmission_NotifiesNobody_AndNeverClears()
    {
        var (attempted, notifier) = BuildNotifier();
        var repo = Substitute.For<IFeedbackSubmissionRepository>();
        var handler = new FeedbackResolvedSubmitterNotificationHandler(notifier, new MarkFeedbackSubmitterNotifiedHandler(repo));

        await handler.HandleAsync(
            Message("FlowOS.Modules.Platform.Domain.Feedback.FeedbackSubmissionResolvedWithoutIssue", Guid.NewGuid(), submittedBy: null),
            CancellationToken.None);

        Assert.Empty(attempted);
        await repo.DidNotReceive().FindByIdAsync(Arg.Any<FeedbackSubmissionId>(), Arg.Any<CancellationToken>());
    }
}
