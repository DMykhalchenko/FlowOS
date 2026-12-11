// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.Audit;
using FlowOS.Modules.Platform.Domain.Audit;

namespace FlowOS.Modules.Platform.Application.PlatformAdmin.Connections;

// DEC-321 (#7585 layer 4) — «Перевірити зʼєднання». The audit entry is light by the owner's ruling (2026-12-11): who asked which service,
// and when; not what it answered. It is written BEFORE the call, so a check that hangs or crashes is still on record.
public sealed class CheckProviderConnectionHandler
{
    private readonly IEnumerable<IProviderConnectionProbe> _probes;
    private readonly OperatorAuditTrail _audit;

    public CheckProviderConnectionHandler(IEnumerable<IProviderConnectionProbe> probes, OperatorAuditTrail audit)
    {
        _probes = probes;
        _audit = audit;
    }

    public async Task<ConnectionCheckResult> HandleAsync(CheckProviderConnectionCommand command, CancellationToken cancellationToken)
    {
        await _audit.RecordOpenAsync(
            command.Operator, OperatorAuditActions.ProviderConnectionCheck, OperatorAuditSubjectKind.IntegrationProvider,
            ProviderConnectionSubjects.IdOf(command.Target), null, cancellationToken).ConfigureAwait(false);

        var probe = _probes.FirstOrDefault(p => p.Target == command.Target);
        return probe is null
            ? ConnectionCheckResult.NotConfigured
            : await probe.ProbeAsync(cancellationToken).ConfigureAwait(false);
    }
}
