// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Notifications.Domain.ActionItems;

// How a closed item was closed (D52-T1, #11005) — the same Done or Expired reads differently by who closed it. Persisted by ORDINAL: append-only, numbers written out (AGENTS.md → Code Conventions).
public enum ActionItemClosedBy
{
    // The world moved: a resolution event arrived, or the clock ran out. What every item closed before this field existed was, so it is the default and the value of an open item.
    Event = 0,

    // A person did it in the product: the host's «Завершити тривогу», «Прибрати» on an unpaid booking.
    Person = 1,
}
