using FlowOS.BuildingBlocks.Domain.Attribution;
using FlowOS.Modules.Platform.Application.Feedback;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

public class SubmitFeedbackHandlerTests
{
    [Fact]
    public async Task Handle_PersistsSubmission_WithAttribution()
    {
        var repository = new FakeFeedbackSubmissionRepository();
        var handler = new SubmitFeedbackHandler(repository);
        var attribution = AttributionInfo.Capture("google", "cpc", null, null, null, "example.com");

        await handler.HandleAsync(
            new SubmitFeedbackCommand("Margaret", "you@example.com", "Something is broken", attribution),
            CancellationToken.None);

        var submission = Assert.Single(repository.Stored);
        Assert.Equal("Margaret", submission.Name);
        Assert.Equal("Something is broken", submission.Message);
        Assert.Equal(attribution, submission.Attribution);
        Assert.Equal(1, repository.SaveCount);
    }

    [Fact]
    public async Task Handle_PersistsEachSubmission_NoDedupe()
    {
        // Unlike CaptureConversionLeadHandler, there is no (email, city) idempotency key here — two
        // genuine messages from the same person are two rows, not a collision.
        var repository = new FakeFeedbackSubmissionRepository();
        var handler = new SubmitFeedbackHandler(repository);

        await handler.HandleAsync(new SubmitFeedbackCommand("Margaret", "you@example.com", "First message", null), CancellationToken.None);
        await handler.HandleAsync(new SubmitFeedbackCommand("Margaret", "you@example.com", "Second message", null), CancellationToken.None);

        Assert.Equal(2, repository.Stored.Count);
        Assert.Equal(2, repository.SaveCount);
    }

    [Fact]
    public async Task Handle_Throws_OnMissingMessage_AndPersistsNothing()
    {
        var repository = new FakeFeedbackSubmissionRepository();
        var handler = new SubmitFeedbackHandler(repository);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.HandleAsync(new SubmitFeedbackCommand("Margaret", null, "  ", null), CancellationToken.None));

        Assert.Equal("feedback.message_required", ex.Message);
        Assert.Empty(repository.Stored);
        Assert.Equal(0, repository.SaveCount);
    }
}
