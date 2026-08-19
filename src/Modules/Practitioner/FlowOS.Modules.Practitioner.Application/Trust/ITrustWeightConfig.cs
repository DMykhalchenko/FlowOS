// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Practitioner.Domain.TrustLedger;

namespace FlowOS.Modules.Practitioner.Application.Trust;

// DEC-024/DEC-027: base_delta is resolved from governed, versioned configuration keyed by act type,
// never supplied by the caller. The aggregate never sees this — only the AppendActEntry handler does.
// Real externalised JSON config under CODEOWNERS arrives in #1098; this contract is stable.
public interface ITrustWeightConfig
{
    bool TryResolveBaseDelta(WeightConfigVersion version, TrustActType actType, out TrustDelta baseDelta);
}
