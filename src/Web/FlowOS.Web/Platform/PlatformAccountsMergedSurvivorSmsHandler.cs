// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Platform.Application.Merges;
using FlowOS.Modules.Platform.Domain.Events;
using Microsoft.Extensions.Localization;
using FlowOS.Web.Localization;

namespace FlowOS.Web.Platform;

// DEC-315 item 3 (#7579) — the one SMS after an account merge, to the phone of the account that survives. The merge itself is raised once
// per pair (a retired account refuses a second merge, #6113), so one event is one message; a provider that cannot send right now makes the
// handler throw and the outbox retries, with nothing sent yet.
public sealed class PlatformAccountsMergedSurvivorSmsHandler : IOutboxEventHandler
{
    private readonly IServiceScopeFactory _scopeFactory;

    public PlatformAccountsMergedSurvivorSmsHandler(IServiceScopeFactory scopeFactory) => _scopeFactory = scopeFactory;

    public string EventType => typeof(PlatformAccountsMerged).FullName!;

    public async Task HandleAsync(OutboxMessage message, CancellationToken cancellationToken)
    {
        var payload = JsonSerializer.Deserialize<Payload>(message.Payload)
            ?? throw new InvalidOperationException("outbox.platform_accounts_merged_unreadable");

        using var scope = _scopeFactory.CreateScope();
        var text = scope.ServiceProvider.GetRequiredService<IStringLocalizer<SharedResource>>()["Sms.platform.accounts_merged"].Value;
        await scope.ServiceProvider.GetRequiredService<NotifyMergeSurvivorHandler>()
            .HandleAsync(new NotifyMergeSurvivorCommand(payload.SurvivorAccountId, text), cancellationToken).ConfigureAwait(false);
    }

    private sealed record Payload(Guid SurvivorAccountId);
}
