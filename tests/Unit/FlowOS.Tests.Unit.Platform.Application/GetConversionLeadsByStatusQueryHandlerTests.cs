using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Application.Conversion;
using FlowOS.Modules.Platform.Domain.Conversion;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

public class GetConversionLeadsByStatusQueryHandlerTests
{
    private static readonly PlatformActorId Operator = PlatformActorId.New();

    [Fact]
    public async Task Handle_UnansweredStatus_ReturnsOnlyUnansweredLeads_OldestFirst()
    {
        var repository = new FakeConversionLeadRepository();
        var older = ConversionLead.Capture(
            "Older", "older@example.com", "Lviv", null, null, new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        var newer = ConversionLead.Capture(
            "Newer", "newer@example.com", "Kyiv", "Yoga", null, new DateTimeOffset(2026, 1, 2, 0, 0, 0, TimeSpan.Zero));
        var answered = ConversionLead.Capture(
            "Answered", "answered@example.com", "Odesa", null, null, new DateTimeOffset(2026, 1, 3, 0, 0, 0, TimeSpan.Zero));
        answered.Answer(Operator, DateTimeOffset.UtcNow);

        await repository.AddAsync(newer, CancellationToken.None);
        await repository.AddAsync(older, CancellationToken.None);
        await repository.AddAsync(answered, CancellationToken.None);

        var handler = new GetConversionLeadsByStatusQueryHandler(repository);

        var result = await handler.HandleAsync(
            new GetConversionLeadsByStatusQuery(ConversionLeadStatus.Unanswered), CancellationToken.None);

        Assert.Equal(2, result.Count);
        Assert.Equal(older.Id.Value, result[0].Id);
        Assert.Equal(newer.Id.Value, result[1].Id);
        Assert.Equal("Yoga", result[1].Discipline);
        Assert.All(result, item => Assert.Null(item.ResolvedByActorId));
    }

    [Fact]
    public async Task Handle_AnsweredStatus_ReturnsOnlyAnsweredLeads_NewestResolvedFirst_WithResolution()
    {
        var repository = new FakeConversionLeadRepository();
        var unanswered = ConversionLead.Capture(
            "Waiting", "waiting@example.com", "Lviv", null, null, new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));

        var dismissed = ConversionLead.Capture(
            "Dismissed", "dismissed@example.com", "Kyiv", null, null, new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        dismissed.Dismiss(Operator, new DateTimeOffset(2026, 1, 5, 0, 0, 0, TimeSpan.Zero));

        var answeredEarlier = ConversionLead.Capture(
            "Answered earlier", "earlier@example.com", "Odesa", null, null, new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        answeredEarlier.Answer(Operator, new DateTimeOffset(2026, 1, 2, 0, 0, 0, TimeSpan.Zero));

        var answeredLater = ConversionLead.Capture(
            "Answered later", "later@example.com", "Dnipro", null, null, new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        answeredLater.Answer(Operator, new DateTimeOffset(2026, 1, 4, 0, 0, 0, TimeSpan.Zero));

        await repository.AddAsync(unanswered, CancellationToken.None);
        await repository.AddAsync(dismissed, CancellationToken.None);
        await repository.AddAsync(answeredEarlier, CancellationToken.None);
        await repository.AddAsync(answeredLater, CancellationToken.None);

        var handler = new GetConversionLeadsByStatusQueryHandler(repository);

        var result = await handler.HandleAsync(
            new GetConversionLeadsByStatusQuery(ConversionLeadStatus.Answered), CancellationToken.None);

        Assert.Equal(2, result.Count);
        Assert.Equal(answeredLater.Id.Value, result[0].Id);
        Assert.Equal(answeredEarlier.Id.Value, result[1].Id);
        Assert.Equal(Operator.Value, result[0].ResolvedByActorId);
        Assert.NotNull(result[0].ResolvedAtUtc);
    }

    [Fact]
    public async Task Handle_DismissedStatus_ReturnsOnlyDismissedLeads()
    {
        var repository = new FakeConversionLeadRepository();
        var dismissed = ConversionLead.Capture(
            "Dismissed", "dismissed@example.com", "Kyiv", null, null, new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        dismissed.Dismiss(Operator, new DateTimeOffset(2026, 1, 5, 0, 0, 0, TimeSpan.Zero));

        var answered = ConversionLead.Capture(
            "Answered", "answered@example.com", "Odesa", null, null, new DateTimeOffset(2026, 1, 1, 0, 0, 0, TimeSpan.Zero));
        answered.Answer(Operator, new DateTimeOffset(2026, 1, 2, 0, 0, 0, TimeSpan.Zero));

        await repository.AddAsync(dismissed, CancellationToken.None);
        await repository.AddAsync(answered, CancellationToken.None);

        var handler = new GetConversionLeadsByStatusQueryHandler(repository);

        var result = await handler.HandleAsync(
            new GetConversionLeadsByStatusQuery(ConversionLeadStatus.Dismissed), CancellationToken.None);

        Assert.Single(result);
        Assert.Equal(dismissed.Id.Value, result[0].Id);
        Assert.Equal(Operator.Value, result[0].ResolvedByActorId);
    }
}
