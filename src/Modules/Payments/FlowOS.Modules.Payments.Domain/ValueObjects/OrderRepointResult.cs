// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Payments.Domain.ValueObjects;

// What RepointSubject did to the balance, so the caller can decide whether the delta needs an explicit
// settlement line (#3447) without the aggregate reaching for settlement rows it does not own.
public readonly record struct OrderRepointResult(long PreviousAmountDueKopecks, long AmountDueKopecks)
{
    public long DeltaKopecks => AmountDueKopecks - PreviousAmountDueKopecks;
}
