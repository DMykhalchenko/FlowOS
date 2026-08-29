// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Application.Privacy;

/// <summary>
/// #4668 — the third outcome nothing handles: a Built package whose delivery never gets a verdict at
/// all. The automated path completes a <c>PrivacyRequest</c> when the notification transport accepts the
/// message, and fails the package when the transport rejects it for good — but a host with no email
/// sender configured (<c>EmailNotificationDispatchWorker</c> returns early, raising neither
/// <c>NotificationSent</c> nor <c>NotificationFailed</c>) or a dispatcher that dies mid-flight produces
/// neither event, ever. The package then sits in Built indefinitely: not delivered, not failed, no
/// reason recorded anywhere, while a complete dossier already sits in the bucket and the operator queue
/// shows a request that looks untouched.
/// </summary>
/// <remarks>
/// Failing it leaves <c>PrivacyRequest</c> untouched — <see cref="Domain.Privacy.DataExportPackage.Fail"/>
/// cannot reach it — so the request reaches a human, with a reason naming the stall rather than the
/// generic ones assembly failure uses, exactly the manual-fallback shape every other failure path in
/// this feature already has.
/// </remarks>
public sealed record FailStalledDataExportPackagesCommand(DateTimeOffset Now, int BatchSize = 200);

public sealed class FailStalledDataExportPackagesHandler
{
    internal const string StallReason = "privacy.export_delivery_stalled";

    private readonly IDataExportPackageRepository _packages;

    public FailStalledDataExportPackagesHandler(IDataExportPackageRepository packages) => _packages = packages;

    public async Task<int> HandleAsync(FailStalledDataExportPackagesCommand command, CancellationToken cancellationToken)
    {
        var stalled = await _packages
            .GetStalledBuiltAsync(command.Now - DataExportDeliveryStallTimeout.Value, command.BatchSize, cancellationToken)
            .ConfigureAwait(false);

        if (stalled.Count == 0)
            return 0;

        foreach (var package in stalled)
            package.Fail(StallReason, command.Now);

        await _packages.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

        return stalled.Count;
    }
}

/// <summary>
/// How long a package may sit Built with no delivery verdict before the sweep treats it as stalled
/// rather than merely in flight.
/// </summary>
/// <remarks>
/// The notification is requested in the SAME handler call that builds the package
/// (<c>BeginDataExportPackageAssemblyHandler.SendAsync</c>), and the dispatch worker that turns a
/// request into a transport verdict polls on the order of seconds. So the ordinary case reaches
/// Delivered or Failed within moments, not hours — this is not tuned against typical latency, it is
/// tuned to be unmistakably past it. 24 hours is generous enough that no plausible transport delay
/// trips it, short enough that a genuinely wedged host (no sender configured, a dead dispatcher) is
/// caught same-day rather than aging toward #4621's day-21 escalation with a complete dossier already
/// sitting in the bucket. A stated constant, not a configuration knob (task DoD) — changing it is a
/// reviewed diff.
/// </remarks>
public static class DataExportDeliveryStallTimeout
{
    public static readonly TimeSpan Value = TimeSpan.FromHours(24);
}
