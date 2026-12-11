// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Application.PlatformAdmin.Connections;

/// <summary>What one check found. Carries no key, no address and no provider text, so nothing a probe read can reach the page (DEC-321).</summary>
/// <param name="SmsBalance">The SMS account's balance in hryvnias, when the SMS provider answered it.</param>
public sealed record ConnectionCheckResult(ConnectionCheckOutcome Outcome, decimal? SmsBalance = null)
{
    public static readonly ConnectionCheckResult NotConfigured = new(ConnectionCheckOutcome.NotConfigured);
}
