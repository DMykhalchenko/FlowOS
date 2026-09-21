// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Application.PlatformAdmin;

/// <summary>
/// The read-audit write failed, so the read returns no data (ADR-0022 §1). A type of its own, because the
/// caller must tell «the audit could not be written» from «the read itself failed» — one is fail-closed by
/// rule, the other is an ordinary error, and the operator is told which.
/// </summary>
public sealed class OperatorAuditFailedException(Exception inner)
    : InvalidOperationException("The operator audit entry could not be written.", inner);
