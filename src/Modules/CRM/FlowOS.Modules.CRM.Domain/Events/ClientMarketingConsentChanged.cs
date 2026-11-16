// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.CRM.Domain.ValueObjects;

namespace FlowOS.Modules.CRM.Domain.Events;

// DEC-281 item 2 — a client switched «Новини простору» on or took it back. Ids and a time only: no name, no contact.
public sealed record ClientMarketingConsentChanged(
    TenantId TenantId,
    ClientId ClientId,
    bool Given,
    DateTimeOffset OccurredAtUtc);
