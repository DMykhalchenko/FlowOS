// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Domain.Events;

// The order now stands for a different subject — a rescheduled booking is the case that motivates it
// (#3443). "Repointed" rather than "appended" because that is the effect: the CURRENT subject moves,
// while the previous one stays on the order's list so the trail back is not lost.
//
// Carries the amount/description restatement (#3447) because it is the same fact, not a second one: a
// repoint onto a differently-priced subject is exactly when what is owed changes.
public sealed record OrderSubjectRepointed(
    TenantId TenantId, OrderId OrderId, string PreviousSubjectRef, string SubjectRef,
    long PreviousAmountDueKopecks, long AmountDueKopecks,
    string PreviousDescription, string Description,
    DateTimeOffset OccurredAt);
