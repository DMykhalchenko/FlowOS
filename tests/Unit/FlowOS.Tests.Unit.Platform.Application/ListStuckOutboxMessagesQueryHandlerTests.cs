// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Outbox;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

public sealed class ListStuckOutboxMessagesQueryHandlerTests
{
    [Fact]
    public async Task OnlyAtOrBeyondMaxAttempts_AndUnhandled_AreReturned()
    {
        var repo = new FakeOutboxAdminRepository();
        var stuck = Guid.NewGuid();
        var notYetStuck = Guid.NewGuid();
        var alreadyHandled = Guid.NewGuid();
        repo.Seed(stuck, attempts: 5, handledAtUtc: null);
        repo.Seed(notYetStuck, attempts: 2, handledAtUtc: null);
        repo.Seed(alreadyHandled, attempts: 5, handledAtUtc: DateTimeOffset.UtcNow);

        var handler = new ListStuckOutboxMessagesQueryHandler(repo);
        var result = await handler.HandleAsync(new ListStuckOutboxMessagesQuery(), CancellationToken.None);

        var row = Assert.Single(result);
        Assert.Equal(stuck, row.Id);
    }
}
