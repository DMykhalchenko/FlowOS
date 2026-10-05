using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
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

// #6977 / DEC-160 — the SUBMITTER-facing feedback status notifications. These reach the one person who wrote
// the feedback and opted in (FeedbackSubmission.SubmittedBy), in-app only, never the admin roster — the mirror
// side of FeedbackSubmissionNotificationHandlerTests. The cross-cutting behaviour under test: the reach-back
// actor is resolved from the AGGREGATE at handle time (never carried on the event), so an opt-in submission
// notifies its actor; an anonymous / did-not-opt-in / already-cleared one does nothing and does not throw; and
// the terminal (resolved-without-issue) handler clears SubmittedBy only after the notification is accepted.
public sealed class FeedbackSubmitterNotificationHandlerTests
{
    private sealed record Attempt(string RecipientRef, string TemplateKey, string CorrelationKey, NotificationChannel Channel);

    // Resolution now reads the aggregate, so the notifier is built around a repository: an opt-in test stubs it
    // to return a captured submission (which still holds SubmittedBy), an anonymous/cleared test leaves it
    // returning null.
    private static (List<Attempt> Attempted, FeedbackSubmitterNotifier Notifier) BuildNotifier(
        IFeedbackSubmissionRepository repository)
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

        var submitterActor = new GetFeedbackSubmitterActorQueryHandler(repository);

        return (attempted, new FeedbackSubmitterNotifier(
            submitterActor, requestNotification, NullLogger<FeedbackSubmitterNotifier>.Instance));
    }

    // An opted-in submission plus a repository that resolves it by id — mirrors a real opt-in row the handlers
    // re-fetch at notification time.
    private static (FeedbackSubmission Submission, IFeedbackSubmissionRepository Repo) OptedIn()
    {
        var submission = FeedbackSubmission.Capture(
            "Margaret", "you@example.com", "Something looks broken", null, DateTimeOffset.UtcNow, PlatformActorId.New());
        var repo = Substitute.For<IFeedbackSubmissionRepository>();
        repo.FindByIdAsync(submission.Id, Arg.Any<CancellationToken>()).Returns(submission);
        return (submission, repo);
    }

    // The event payload carries ONLY the submission id now — the actor is never serialised into the outbox.
    private static OutboxMessage Message(string eventType, Guid submissionId) =>
        OutboxMessage.For(
            null,
            eventType,
            JsonSerializer.Serialize(new { SubmissionId = new { Value = submissionId } }),
            DateTimeOffset.UtcNow);

    [Fact]
    public async Task Received_OptInSubmitter_NotifiesTheActorInApp()
    {
        var (submission, repo) = OptedIn();
        var (attempted, notifier) = BuildNotifier(repo);
        var handler = new FeedbackReceivedSubmitterNotificationHandler(notifier);

        await handler.HandleAsync(
            Message("FlowOS.Modules.Platform.Domain.Feedback.FeedbackSubmissionCaptured", submission.Id.Value),
            CancellationToken.None);

        var attempt = Assert.Single(attempted);
        Assert.Equal($"actor:{submission.SubmittedBy!.Value.Value}", attempt.RecipientRef);
        Assert.Equal(NotificationChannel.InApp, attempt.Channel);
        Assert.Equal("platform.feedback_received", attempt.TemplateKey);
        Assert.Equal(submission.Id.Value.ToString(), attempt.CorrelationKey);
    }

    [Fact]
    public async Task Received_AnonymousSubmission_NotifiesNobody_WithoutThrowing()
    {
        // No opt-in row for this id — the repository resolves nothing, so the notifier sends nothing.
        var repo = Substitute.For<IFeedbackSubmissionRepository>();
        var (attempted, notifier) = BuildNotifier(repo);
        var handler = new FeedbackReceivedSubmitterNotificationHandler(notifier);

        await handler.HandleAsync(
            Message("FlowOS.Modules.Platform.Domain.Feedback.FeedbackSubmissionCaptured", Guid.NewGuid()),
            CancellationToken.None);

        Assert.Empty(attempted);
    }

    [Fact]
    public async Task Started_OptInSubmitter_NotifiesWithTheInProgressKey()
    {
        var (submission, repo) = OptedIn();
        var (attempted, notifier) = BuildNotifier(repo);
        var handler = new FeedbackStartedSubmitterNotificationHandler(notifier);

        await handler.HandleAsync(
            Message("FlowOS.Modules.Platform.Domain.Feedback.FeedbackSubmissionStarted", submission.Id.Value),
            CancellationToken.None);

        Assert.Equal("platform.feedback_in_progress", Assert.Single(attempted).TemplateKey);
    }

    [Fact]
    public async Task IssueLinked_OptInSubmitter_NotifiesWithTheIssueCreatedKey()
    {
        var (submission, repo) = OptedIn();
        var (attempted, notifier) = BuildNotifier(repo);
        var handler = new FeedbackIssueLinkedSubmitterNotificationHandler(notifier);

        await handler.HandleAsync(
            Message("FlowOS.Modules.Platform.Domain.Feedback.FeedbackIssueLinked", submission.Id.Value),
            CancellationToken.None);

        Assert.Equal("platform.feedback_issue_created", Assert.Single(attempted).TemplateKey);
    }

    [Fact]
    public async Task Resolved_OptInSubmitter_NotifiesWithReviewedKey_AndClearsSubmittedBy()
    {
        var (submission, repo) = OptedIn();
        var (attempted, notifier) = BuildNotifier(repo);
        var markNotified = new MarkFeedbackSubmitterNotifiedHandler(repo);

        var handler = new FeedbackResolvedSubmitterNotificationHandler(notifier, markNotified);

        await handler.HandleAsync(
            Message("FlowOS.Modules.Platform.Domain.Feedback.FeedbackSubmissionResolvedWithoutIssue", submission.Id.Value),
            CancellationToken.None);

        Assert.Equal("platform.feedback_reviewed", Assert.Single(attempted).TemplateKey);
        // Delivery-confirmed clear (AC4): the id is gone, and the clear went through the aggregate + the repo.
        Assert.Null(submission.SubmittedBy);
        await repo.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Resolved_AnonymousSubmission_NotifiesNobody_AndNeverClears()
    {
        var repo = Substitute.For<IFeedbackSubmissionRepository>();
        var (attempted, notifier) = BuildNotifier(repo);
        var handler = new FeedbackResolvedSubmitterNotificationHandler(notifier, new MarkFeedbackSubmitterNotifiedHandler(repo));

        await handler.HandleAsync(
            Message("FlowOS.Modules.Platform.Domain.Feedback.FeedbackSubmissionResolvedWithoutIssue", Guid.NewGuid()),
            CancellationToken.None);

        Assert.Empty(attempted);
        // No actor resolved → nothing delivered → no delivery-confirmed clear.
        await repo.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    // #6977 released leg — the terminal note for a LINKED-ISSUE submission, driven by the Releases event
    // ReleaseNotePublished (issue numbers, not a submission id). The event payload carries only IssueNumbers.
    private static OutboxMessage ReleaseMessage(params int[] issueNumbers) =>
        OutboxMessage.For(
            null,
            "FlowOS.Modules.Platform.Domain.Releases.ReleaseNotePublished",
            JsonSerializer.Serialize(new { IssueNumbers = issueNumbers }),
            DateTimeOffset.UtcNow);

    private static FeedbackReleasedSubmitterNotificationHandler ReleasedHandler(
        IFeedbackSubmissionRepository repo, out List<Attempt> attempted, bool flagOn = true)
    {
        (attempted, var notifier) = BuildNotifier(repo);
        var flags = Substitute.For<IReleaseFlagGate>();
        flags.IsEnabled(Arg.Any<ReleaseFlag>()).Returns(flagOn);
        return new FeedbackReleasedSubmitterNotificationHandler(
            flags,
            new GetOptedInSubmittersForReleasedIssuesQueryHandler(repo),
            notifier,
            new MarkFeedbackSubmitterNotifiedHandler(repo));
    }

    [Fact]
    public async Task Released_OptInSubmitterOfAReleasedIssue_NotifiesWithReleasedKey_AndClearsSubmittedBy()
    {
        var (submission, repo) = OptedIn();
        repo.GetOptedInByLinkedIssueNumbersAsync(Arg.Any<IReadOnlyCollection<int>>(), Arg.Any<CancellationToken>())
            .Returns([submission.Id]);
        var handler = ReleasedHandler(repo, out var attempted);

        await handler.HandleAsync(ReleaseMessage(7001), CancellationToken.None);

        Assert.Equal("platform.feedback_released", Assert.Single(attempted).TemplateKey);
        // Terminal note for a linked-issue submission: delivery-confirmed clear, same path as resolved-without-issue.
        Assert.Null(submission.SubmittedBy);
        await repo.Received(1).SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Released_NoSubmissionLinkedToAReleasedIssue_NotifiesNobody_AndNeverClears()
    {
        var repo = Substitute.For<IFeedbackSubmissionRepository>();
        repo.GetOptedInByLinkedIssueNumbersAsync(Arg.Any<IReadOnlyCollection<int>>(), Arg.Any<CancellationToken>())
            .Returns([]);
        var handler = ReleasedHandler(repo, out var attempted);

        await handler.HandleAsync(ReleaseMessage(9999), CancellationToken.None);

        Assert.Empty(attempted);
        await repo.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Released_EmptyIssueNumbers_SkipsTheQueryEntirely()
    {
        var repo = Substitute.For<IFeedbackSubmissionRepository>();
        var handler = ReleasedHandler(repo, out var attempted);

        await handler.HandleAsync(ReleaseMessage(), CancellationToken.None);

        Assert.Empty(attempted);
        await repo.DidNotReceive().GetOptedInByLinkedIssueNumbersAsync(
            Arg.Any<IReadOnlyCollection<int>>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Released_SubmissionClearedBetweenQueryAndDrain_NotifiesNobody_AndNeverClears()
    {
        // The opt-in gate is single-sourced in the notifier (DEC-160): even though the query returned this id,
        // the actor was cleared before the drain, so the notifier resolves nobody and the clear never runs.
        var (submission, repo) = OptedIn();
        submission.MarkSubmitterNotified();
        repo.GetOptedInByLinkedIssueNumbersAsync(Arg.Any<IReadOnlyCollection<int>>(), Arg.Any<CancellationToken>())
            .Returns([submission.Id]);
        var handler = ReleasedHandler(repo, out var attempted);

        await handler.HandleAsync(ReleaseMessage(7001), CancellationToken.None);

        Assert.Empty(attempted);
        await repo.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Released_FlagOff_NotifiesNobody_AndDoesNotEvenQuery()
    {
        // Gated behind ReleaseFlags.ReleaseNotifications: dark until the owner flips it. The event is still
        // marked handled (returns normally), the window is never retro-announced when the flag flips on.
        var (submission, repo) = OptedIn();
        repo.GetOptedInByLinkedIssueNumbersAsync(Arg.Any<IReadOnlyCollection<int>>(), Arg.Any<CancellationToken>())
            .Returns([submission.Id]);
        var handler = ReleasedHandler(repo, out var attempted, flagOn: false);

        await handler.HandleAsync(ReleaseMessage(7001), CancellationToken.None);

        Assert.Empty(attempted);
        Assert.NotNull(submission.SubmittedBy);
        await repo.DidNotReceive().GetOptedInByLinkedIssueNumbersAsync(
            Arg.Any<IReadOnlyCollection<int>>(), Arg.Any<CancellationToken>());
        await repo.DidNotReceive().SaveChangesAsync(Arg.Any<CancellationToken>());
    }
}
