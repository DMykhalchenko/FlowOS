// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Telegram.Application.PlatformAdmin;
using Xunit;

namespace FlowOS.Tests.Unit.Telegram.Application;

public sealed class StudioTelegramBotForOperatorTests
{
    private static readonly OperatorContext Operator = new(PlatformActorId.New(), "corr-6029");

    [Fact]
    public async Task Handle_ReadsTheRequestedStudio_AndReturnsWhatTheRepositoryHolds()
    {
        var studio = Guid.NewGuid();
        var bot = new StudioTelegramBot(true, DateTimeOffset.UtcNow, null);
        var repository = new FakeRepository(bot);

        var result = await new GetStudioTelegramBotForOperatorHandler(repository)
            .HandleAsync(new GetStudioTelegramBotForOperatorQuery(Operator, studio), CancellationToken.None);

        Assert.Equal(studio, repository.LastStudio);
        Assert.Same(bot, result);
    }

    [Fact]
    public async Task Handle_ForAStudioWithNoBot_ReturnsNull_AFactRatherThanAnError()
    {
        var result = await new GetStudioTelegramBotForOperatorHandler(new FakeRepository(null))
            .HandleAsync(new GetStudioTelegramBotForOperatorQuery(Operator, Guid.NewGuid()), CancellationToken.None);

        Assert.Null(result);
    }

    [Fact]
    public async Task Handle_WhenTheReadFails_Throws_SoTheSectionCannotReadAsNoBotOrHealthy()
    {
        var repository = new FakeRepository(null) { Fail = true };

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            new GetStudioTelegramBotForOperatorHandler(repository)
                .HandleAsync(new GetStudioTelegramBotForOperatorQuery(Operator, Guid.NewGuid()), CancellationToken.None));
    }

    // State only: the shape the operator receives has nowhere to put the bot token or the webhook secret.
    [Fact]
    public void TheOperatorView_CarriesStateOnly_NeverATokenOrASecret()
    {
        var properties = typeof(StudioTelegramBot).GetProperties().Select(p => p.Name).Order().ToArray();

        Assert.Equal(["ConfiguredAtUtc", "DisabledAtUtc", "IsEnabled"], properties);
    }

    private sealed class FakeRepository(StudioTelegramBot? bot) : IPlatformAdminTelegramBotRepository
    {
        public Guid LastStudio { get; private set; }

        public bool Fail { get; init; }

        public Task<StudioTelegramBot?> FindForStudioAsync(Guid studioId, CancellationToken cancellationToken)
        {
            LastStudio = studioId;
            return Fail ? throw new InvalidOperationException("read failed") : Task.FromResult(bot);
        }
    }
}
