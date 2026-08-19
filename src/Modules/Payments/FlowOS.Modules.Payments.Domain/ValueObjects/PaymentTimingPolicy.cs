// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Payments.Domain.ValueObjects;

// #2949 — the studio's booking online-prepay policy. Off is the safe default (current pay-at-studio
// behaviour: a booking is created directly, no online payment). Optional lets the student choose
// pay-now or pay-at-studio; Required makes online prepay mandatory for a priced class when a provider
// is connected. Consumed by the booking flow (#2950) and the LiqPay checkout wiring (#2951).
public enum PaymentTimingPolicy
{
    Off = 0,
    Optional = 1,
    Required = 2,
}
