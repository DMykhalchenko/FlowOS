// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Payments.Application.Quotas;

// The zone the months of the online-payment limit are drawn in (DEC-433 item 3: the calendar month in the payee's own zone, the zone the
// online-class quota uses for its week). Implemented in Web by the studio clock; Payments does not know where the zone comes from.
public interface IPaymentsTimeZone
{
    TimeZoneInfo Zone { get; }
}
