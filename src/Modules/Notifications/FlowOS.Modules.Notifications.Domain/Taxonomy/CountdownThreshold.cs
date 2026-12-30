// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Notifications.Domain.Taxonomy;

// DEC-234/273/454 — how long before a class «Актуальне» starts the countdown and the leader is pushed. The number is the lead in minutes and is what is stored.
public enum CountdownThreshold
{
    Off = 0,
    Minutes15 = 15,
    Minutes30 = 30,
    Minutes60 = 60,
}

public static class CountdownThresholdDefault
{
    // DEC-273 (D26-C2): one personal value for the countdown strip and for «Зараз»; the strip starts 60 minutes ahead unless the person picked another.
    public const CountdownThreshold Value = CountdownThreshold.Minutes60;

    // DEC-454 (#13642): a leader who never picked a value is pushed 15 minutes ahead (D52-X25), not the strip's 60.
    public const CountdownThreshold LeaderPush = CountdownThreshold.Minutes15;
}
