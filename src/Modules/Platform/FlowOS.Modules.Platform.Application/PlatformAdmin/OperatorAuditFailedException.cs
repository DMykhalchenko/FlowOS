// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Application.PlatformAdmin;

/// <summary>
/// The read-audit write failed, so the read returns no data (ADR-0022 §1). A type of its own, because the
/// caller must tell «the audit could not be written» from «the read itself failed» — one is fail-closed by
/// rule, the other is an ordinary error, and the operator is told which.
/// </summary>
public sealed class OperatorAuditFailedException : InvalidOperationException
{
    private const string DefaultMessage = "The operator audit entry could not be written.";

    public OperatorAuditFailedException()
        : base(DefaultMessage)
    {
    }

    public OperatorAuditFailedException(string message)
        : base(message)
    {
    }

    public OperatorAuditFailedException(Exception inner)
        : base(DefaultMessage, inner)
    {
    }

    public OperatorAuditFailedException(string message, Exception inner)
        : base(message, inner)
    {
    }
}
