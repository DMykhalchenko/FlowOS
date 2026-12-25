// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.DeveloperPlatform.Application.Accounts;
using FlowOS.Modules.DeveloperPlatform.Application.Apps;

namespace FlowOS.Modules.DeveloperPlatform.Application.Operator;

public sealed class ListDevelopersForOperatorHandler(IDeveloperAccountRepository developers, IAppRegistrationRepository apps)
{
    public async Task<IReadOnlyList<DeveloperForOperator>> HandleAsync(CancellationToken cancellationToken)
    {
        var rows = new List<DeveloperForOperator>();
        foreach (var account in await developers.ListAsync(cancellationToken).ConfigureAwait(false))
        {
            var owned = await apps.GetOfDeveloperAsync(account.Id, cancellationToken).ConfigureAwait(false);
            rows.Add(new DeveloperForOperator(
                account.Id, account.DisplayName, account.RegisteredAt, account.IsVerified,
                account.SuspensionKind, account.SuspensionReason, account.SuspendedAt,
                [.. owned.Select(a => new DeveloperAppForOperator(a.Id, a.Name, a.Visibility))]));
        }

        return rows;
    }
}
