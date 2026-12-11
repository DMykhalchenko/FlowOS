// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.PlatformAdmin.Connections;

namespace FlowOS.Modules.Platform.Infrastructure.PlatformAdmin.Connections;

// The SMS provider is checked by asking its balance, live: the one call it answers that proves the key without sending a message.
internal sealed class SmsConnectionProbe : IProviderConnectionProbe
{
    private readonly ISmsBalanceReader _balance;

    public SmsConnectionProbe(ISmsBalanceReader balance) => _balance = balance;

    public ConnectionCheckTarget Target => ConnectionCheckTarget.Sms;

    public Task<ConnectionCheckResult> ProbeAsync(CancellationToken cancellationToken) => _balance.ReadAsync(TimeSpan.Zero, cancellationToken);
}
