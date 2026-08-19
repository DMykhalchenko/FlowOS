// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Payments.Domain.ValueObjects;

public readonly record struct MonobankInvoiceId(string Value)
{
    public override string ToString() => Value;
}
