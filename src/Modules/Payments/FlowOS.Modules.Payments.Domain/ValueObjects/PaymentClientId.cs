// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Payments.Domain.ValueObjects;

/// <summary>Cross-module mirror of the client identity — no dependency on CRM.</summary>
public readonly record struct PaymentClientId(Guid Value);
