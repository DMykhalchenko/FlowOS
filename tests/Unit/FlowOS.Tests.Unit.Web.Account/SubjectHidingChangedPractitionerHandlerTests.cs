using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Platform.Domain.Hiding;
using FlowOS.Modules.Practitioner.Application.Hiding;
using FlowOS.Web.Hiding;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

// #9975, DEC-139 — the Practitioner module's consumer. The Payload record is private to the handler and mirrors Platform's event by hand, so the way the outbox
// really serialises the event (JsonSerializer.Serialize(event, type), DomainEventOutboxInterceptor) is what these tests feed it.
public sealed class SubjectHidingChangedPractitionerHandlerTests
{
    [Theory]
    [InlineData(HidingLevel.None, HidingLevels.None)]
    [InlineData(HidingLevel.Catalogue, HidingLevels.Catalogue)]
    [InlineData(HidingLevel.Everywhere, HidingLevels.Everywhere)]
    public void HidingLevels_AreTheNumbersOfPlatformsEnum(HidingLevel level, int number) =>
        Assert.Equal(number, (int)level);

    [Fact]
    public async Task Handle_ReadsWhatTheOutboxWrote_ActorLevelAndVersion()
    {
        var actor = PlatformActorId.New();
        var projection = new RecordingProjection();
        var handler = new SubjectHidingChangedPractitionerHandler(new ApplySubjectHidingChangedHandler(projection), projection);
        var written = new SubjectHidingChanged(actor, HidingLevel.Everywhere, 7, DateTimeOffset.UnixEpoch);

        await handler.HandleAsync(Message(written), CancellationToken.None);

        var applied = Assert.Single(projection.Applied);
        Assert.Equal((actor, HidingLevels.Everywhere, 7L), applied);
    }

    [Fact]
    public void EventType_IsThePlatformEventsFullName() =>
        Assert.Equal(typeof(SubjectHidingChanged).FullName, Handler(new RecordingProjection()).EventType);

    [Fact]
    public async Task Handle_AnUnreadablePayload_Throws_SoTheDrainRetriesAndNothingIsSilentlyDropped()
    {
        var handler = Handler(new RecordingProjection());

        await Assert.ThrowsAnyAsync<Exception>(() => handler.HandleAsync(OutboxMessage.For(null, typeof(SubjectHidingChanged).FullName!, "null", DateTimeOffset.UnixEpoch), CancellationToken.None));
    }

    private static SubjectHidingChangedPractitionerHandler Handler(RecordingProjection projection) =>
        new(new ApplySubjectHidingChangedHandler(projection), projection);

    private static OutboxMessage Message(SubjectHidingChanged written) =>
        OutboxMessage.For(null, typeof(SubjectHidingChanged).FullName!, JsonSerializer.Serialize(written, written.GetType()), written.OccurredAtUtc);

    private sealed class RecordingProjection : IHiddenActorProjection
    {
        public List<(PlatformActorId Actor, int Level, long Version)> Applied { get; } = [];

        public Task ApplyAsync(PlatformActorId actorId, int level, long version, CancellationToken cancellationToken)
        {
            Applied.Add((actorId, level, version));
            return Task.CompletedTask;
        }

        public Task MarkSeededAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task<bool> IsSeededAsync(CancellationToken cancellationToken) => Task.FromResult(true);
    }
}
