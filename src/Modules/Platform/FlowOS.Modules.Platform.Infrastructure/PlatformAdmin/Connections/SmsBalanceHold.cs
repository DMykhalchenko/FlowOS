// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Platform.Application.PlatformAdmin.Connections;

namespace FlowOS.Modules.Platform.Infrastructure.PlatformAdmin.Connections;

// The last balance the SMS provider answered, held for the process's life (a singleton), so the table's reading is not a provider call
// per page load. Only an Ok reading is held: a refusal or an outage is asked again next time rather than repeated from memory.
internal sealed class SmsBalanceHold
{
    private readonly Lock _gate = new();
    private (ConnectionCheckResult Reading, DateTimeOffset At)? _held;

    public ConnectionCheckResult? YoungerThan(TimeSpan maxAge, DateTimeOffset now)
    {
        lock (_gate)
        {
            return _held is { } held && maxAge > TimeSpan.Zero && now - held.At < maxAge ? held.Reading : null;
        }
    }

    public void Keep(ConnectionCheckResult reading, DateTimeOffset now)
    {
        if (reading.Outcome is not ConnectionCheckOutcome.Ok)
            return;

        lock (_gate)
        {
            _held = (reading, now);
        }
    }
}
