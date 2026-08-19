// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Payments.Domain.ValueObjects;

namespace FlowOS.Modules.Payments.Application.Registry;

// #2874 — the feature-flag layer of the payment provider registry, mirroring Integrations'
// IIntegrationFeatureFlags. It answers ONLY "is this provider turned on for the platform", so the set of
// providers a studio can connect is config-driven, not a hardcoded array in the settings component.
//
// Provider-level only, deliberately: Payments has no provider×capability matrix today (a PaymentProvider is
// connected as a whole — see PaymentProviderConnection), unlike Integrations' Google×CalendarSync. When a
// real capability dimension appears (e.g. gating which provider may issue a RecurringToken for subscriptions,
// #3180's concern), extend this the way Integrations did — do not invent a speculative taxonomy here.
public interface IPaymentFeatureFlags
{
    bool IsProviderEnabled(PaymentProvider provider);
}
