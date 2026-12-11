// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Application.PlatformAdmin.Connections;

/// <summary>The SMS provider's account balance.</summary>
public interface ISmsBalanceReader
{
    /// <summary>
    /// A reading no older than <paramref name="maxAge"/>: a held one when it is young enough, else a live call. <see cref="TimeSpan.Zero"/>
    /// always calls, which is what «Перевірити зʼєднання» asks for; the table asks for a few minutes, so a page load is not a call each time.
    /// </summary>
    Task<ConnectionCheckResult> ReadAsync(TimeSpan maxAge, CancellationToken cancellationToken);
}
