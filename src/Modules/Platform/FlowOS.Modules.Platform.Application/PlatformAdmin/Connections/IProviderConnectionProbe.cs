// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Application.PlatformAdmin.Connections;

/// <summary>
/// One live call to one outside service. An implementation answers every failure as an outcome and never throws for one; it never logs or
/// returns the key it used. The Telegram probe is the Web host's, because the bot belongs to the Telegram module, which this one does not see.
/// </summary>
public interface IProviderConnectionProbe
{
    ConnectionCheckTarget Target { get; }

    Task<ConnectionCheckResult> ProbeAsync(CancellationToken cancellationToken);
}
