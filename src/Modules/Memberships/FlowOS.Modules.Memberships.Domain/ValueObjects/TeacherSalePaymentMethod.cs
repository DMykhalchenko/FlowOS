// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Memberships.Domain.ValueObjects;

// #12666 — how the teacher took the money in person («Готівка» / «Термінал»). Persisted as a string.
public enum TeacherSalePaymentMethod
{
    Cash = 0,
    Terminal = 1,
}
