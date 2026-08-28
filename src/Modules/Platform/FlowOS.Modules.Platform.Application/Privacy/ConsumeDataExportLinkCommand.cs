// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Domain.Privacy;

namespace FlowOS.Modules.Platform.Application.Privacy;

/// <summary>
/// Somebody presented the token and wants the bytes; answers with the key they are stored under (#4617).
/// </summary>
public sealed record ConsumeDataExportLinkCommand(DataExportPackageId PackageId, string Token);

public sealed class ConsumeDataExportLinkHandler
{
    // Two simultaneous downloads is the case this exists for, so a couple of retries covers it. A number
    // large enough to matter would mean something else is wrong, and spinning would hold a request open
    // while it happened.
    private const int Attempts = 3;

    private readonly IDataExportPackageRepository _packages;

    public ConsumeDataExportLinkHandler(IDataExportPackageRepository packages) => _packages = packages;

    /// <summary>The artefact reference to serve, once the use has actually been spent.</summary>
    /// <remarks>
    /// <para>Every refusal comes out of the aggregate: a wrong token, an expired link and an exhausted one
    /// are ITS decisions, and this handler re-checks none of them (ADR-0011 §3 — an access rule enforced
    /// at the edge holds until a second caller appears). The three keys are deliberately distinguishable
    /// in the log and must be rendered as one flat 404 by the endpoint (#4619).</para>
    ///
    /// <para>The retry is the <c>xmin</c> race, not a domain concern: two downloads that both read
    /// <c>UseCount = 4</c> would both write 5, overspending the ruled budget and under-counting the audit
    /// trail. The loser re-reads the winner's count and asks the aggregate again — which is what makes the
    /// budget hold, since the second call may now legitimately be refused as exhausted.</para>
    /// </remarks>
    public async Task<string> HandleAsync(ConsumeDataExportLinkCommand command, CancellationToken cancellationToken)
    {
        var package = await _packages.FindByIdAsync(command.PackageId, cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("privacy.export_link_invalid");

        for (var attempt = 1; ; attempt++)
        {
            package.ConsumeLink(command.Token, DateTimeOffset.UtcNow);

            if (await _packages.TrySaveChangesAsync(cancellationToken).ConfigureAwait(false))
                return package.ArtifactRef ?? throw new InvalidOperationException("privacy.export_link_invalid");

            // Re-read whether or not this was the last attempt: the events of the losing attempt were
            // already dropped by TrySaveChangesAsync, and what is left is a tracked instance carrying a use
            // that was never committed. Detaching it is what stops a later commit in this scope from
            // writing it.
            var reread = await _packages.ReReadAsync(package, cancellationToken).ConfigureAwait(false);

            if (attempt == Attempts)
                throw new InvalidOperationException("privacy.export_link_contended");

            package = reread ?? throw new InvalidOperationException("privacy.export_link_invalid");
        }
    }
}
