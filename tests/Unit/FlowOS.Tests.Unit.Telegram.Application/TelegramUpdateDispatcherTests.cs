using System.Diagnostics.Metrics;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Unit.Telegram.Application;

public sealed class TelegramUpdateDispatcherTests
{
    private static readonly TenantId TenantId = new(Guid.NewGuid());

    private static TelegramUpdateDispatcher BuildDispatcher(
        ITelegramDeduplicationStore dedup,
        IEnumerable<ITelegramUpdateHandler>? handlers = null)
    {
        return new TelegramUpdateDispatcher(
            handlers ?? [],
            dedup,
            new TestMeterFactory(),
            NullLogger<TelegramUpdateDispatcher>.Instance);
    }

    [Fact]
    public async Task Duplicate_update_is_skipped_without_invoking_handler()
    {
        var dedup = Substitute.For<ITelegramDeduplicationStore>();
        dedup.IsDuplicateAsync(TenantId, 42L, default).ReturnsForAnyArgs(true);

        var handler = Substitute.For<ITelegramUpdateHandler>();
        handler.CanHandle(Arg.Any<TelegramUpdate>()).Returns(true);

        var dispatcher = BuildDispatcher(dedup, [handler]);
        var update = new TelegramUpdate(42L, "message", null, null, null, null, null);

        await dispatcher.DispatchAsync(TenantId, update, default);

        await handler.DidNotReceive().HandleAsync(Arg.Any<TenantId>(), Arg.Any<TelegramUpdate>(), Arg.Any<CancellationToken>());
        await dedup.DidNotReceive().MarkProcessedAsync(Arg.Any<TenantId>(), Arg.Any<long>(), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Non_duplicate_update_is_dispatched_and_marked_processed()
    {
        var dedup = Substitute.For<ITelegramDeduplicationStore>();
        dedup.IsDuplicateAsync(TenantId, 99L, default).ReturnsForAnyArgs(false);

        var handler = Substitute.For<ITelegramUpdateHandler>();
        handler.CanHandle(Arg.Any<TelegramUpdate>()).Returns(true);

        var dispatcher = BuildDispatcher(dedup, [handler]);
        var update = new TelegramUpdate(99L, "message", null, null, null, null, null);

        await dispatcher.DispatchAsync(TenantId, update, default);

        await handler.Received(1).HandleAsync(TenantId, update, Arg.Any<CancellationToken>());
        await dedup.Received(1).MarkProcessedAsync(TenantId, 99L, Arg.Any<CancellationToken>());
    }

    private sealed class TestMeterFactory : IMeterFactory
    {
        private readonly List<Meter> _meters = [];

        public Meter Create(MeterOptions options)
        {
            var meter = new Meter(options.Name, options.Version);
            _meters.Add(meter);
            return meter;
        }

        public void Dispose()
        {
            foreach (var m in _meters) m.Dispose();
        }
    }
}
