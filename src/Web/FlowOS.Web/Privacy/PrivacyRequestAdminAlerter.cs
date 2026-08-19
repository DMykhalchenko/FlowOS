// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Privacy;
using FlowOS.Modules.Platform.Domain.Privacy;
using FlowOS.Web.Platform;

namespace FlowOS.Web.Privacy;

/// <summary>
/// Tells whoever currently holds a platform admin role that a privacy request wants attention, and
/// records on the request that they were told (#3883 arrival, #3915 reminder).
/// </summary>
/// <remarks>
/// The fan-out itself lives in <see cref="PlatformAdminAlerter"/>, shared with every other platform-scoped
/// alert (#3922). What is privacy's own — and the reason this class still exists — is the rule that the
/// request is stamped ONLY when somebody was really reached: an unstamped request is what brings the sweep
/// back once somebody holds the role.
/// </remarks>
public sealed class PrivacyRequestAdminAlerter
{
    private readonly PlatformAdminAlerter _alerter;
    private readonly MarkPrivacyRequestAlertedHandler _markAlerted;

    public PrivacyRequestAdminAlerter(
        PlatformAdminAlerter alerter,
        MarkPrivacyRequestAlertedHandler markAlerted)
    {
        _alerter = alerter;
        _markAlerted = markAlerted;
    }

    /// <summary>
    /// Notifies every current platform administrator about <paramref name="requestId"/>, then stamps the
    /// request if at least one of them was reached.
    /// </summary>
    /// <param name="correlationKey">
    /// What makes this alert distinct from every other alert about the same request. The arrival alert
    /// passes the request id; a reminder passes an id-plus-window key, because a correlation reused
    /// across reminders would be refused as a duplicate forever on the in-app channel — whose guard
    /// ignores status by design — and the second reminder would silently never arrive.
    /// </param>
    /// <returns><c>true</c> when somebody was told.</returns>
    public async Task<bool> AlertAsync(
        PrivacyRequestId requestId,
        string templateKey,
        string correlationKey,
        CancellationToken cancellationToken)
    {
        var reached = await _alerter
            .AlertAsync(templateKey, correlationKey, $"Privacy request {requestId.Value}", parameters: null, cancellationToken)
            .ConfigureAwait(false);

        if (reached)
        {
            await _markAlerted
                .HandleAsync(new MarkPrivacyRequestAlertedCommand(requestId, DateTimeOffset.UtcNow), cancellationToken)
                .ConfigureAwait(false);
        }

        // Nobody was told: the request stays unstamped and the sweep will try again — which is the right
        // outcome even though it may refuse again. The reason it reached nobody is logged by the alerter.
        return reached;
    }
}
