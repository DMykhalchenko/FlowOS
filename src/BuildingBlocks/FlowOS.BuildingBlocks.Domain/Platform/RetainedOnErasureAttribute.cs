// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Domain.Platform;

/// <summary>
/// An aggregate whose rows the stand purge (<c>OwnedDataEraser</c>) never deletes, because the store refuses it on purpose — the trust ledger is append-only by trigger (DEC-054) and is anonymised, not erased
/// (DEC-055). The reason is the argument: a bare marker would be read as «forgotten». The ledger keeps an actor id and opaque subject references only.
/// </summary>
[AttributeUsage(AttributeTargets.Class, Inherited = false)]
public sealed class RetainedOnErasureAttribute(string reason) : Attribute
{
    public string Reason { get; } = reason;
}
