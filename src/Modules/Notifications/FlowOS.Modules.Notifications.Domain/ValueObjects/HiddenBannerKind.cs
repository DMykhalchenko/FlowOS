// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Notifications.Domain.ValueObjects;

// Which banner at the top of «Актуальне» a person closed (DEC-273, D26-C3). Persisted by ORDINAL: append-only, values explicit.
public enum HiddenBannerKind
{
    CountdownStrip = 0,
    AlarmCard = 1,
}
