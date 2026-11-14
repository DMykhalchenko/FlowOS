// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Integrations.Application.AirAlarm;

namespace FlowOS.Modules.Integrations.Infrastructure.AirAlarm;

// In memory by design, like the held schedules: the status is a fact about THIS process's last reads; after a restart it is Unknown until the first poll says otherwise.
internal sealed class InMemoryAlarmSourceHealth : IAlarmSourceHealth
{
    private readonly object _gate = new();
    private DateTimeOffset? _lastRead;
    private DateTimeOffset? _failingSince;

    public AlarmSourceStatus Current
    {
        get
        {
            lock (_gate)
                return new AlarmSourceStatus(_lastRead, _failingSince);
        }
    }

    public void RecordSuccess(DateTimeOffset at)
    {
        lock (_gate)
        {
            _lastRead = at;
            _failingSince = null;
        }
    }

    public void RecordFailure(DateTimeOffset at)
    {
        lock (_gate)
            _failingSince ??= at;
    }
}
