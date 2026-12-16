// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.DeveloperPlatform.Application.Accounts;
using FlowOS.Modules.DeveloperPlatform.Application.Apps;
using FlowOS.Modules.DeveloperPlatform.Application.Misconduct;

namespace FlowOS.Modules.DeveloperPlatform.Application.DeveloperConsole;

public sealed class ReadDeveloperConsoleHandler(
    IDeveloperAccountRepository developers, IAppRegistrationRepository apps, IAppMisconductRepository reports)
{
    // Null: the person has not registered as a developer.
    public async Task<DeveloperConsoleView?> HandleAsync(PlatformActorId actorId, CancellationToken cancellationToken)
    {
        var account = await developers.FindByActorAsync(actorId, cancellationToken).ConfigureAwait(false);
        if (account is null)
            return null;

        var own = await apps.GetOfDeveloperAsync(account.Id, cancellationToken).ConfigureAwait(false);
        var filed = await reports.GetReportsOfAppsAsync([.. own.Select(a => a.Id)], cancellationToken).ConfigureAwait(false);
        var answers = await reports.GetResponsesAsync([.. filed.Select(r => r.Id)], cancellationToken).ConfigureAwait(false);
        return new DeveloperConsoleView(account, own, filed, answers);
    }
}
