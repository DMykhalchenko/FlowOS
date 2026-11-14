// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;

namespace FlowOS.Modules.Integrations.Domain.Entities;

/// <summary>
/// A signal FlowOS has already processed, kept by its <see cref="SourceEventId"/> so a retry, a poll overlap or a second instance
/// cannot apply it twice (integration-guidelines.md → Event consumption). Platform-global, like the state it guards.
/// </summary>
public sealed class AlarmSignalInboxEntry : IPlatformGlobal
{
    public string SourceEventId { get; private set; } = string.Empty;

    public DateTimeOffset ReceivedAtUtc { get; private set; }

    private AlarmSignalInboxEntry() { }

    public AlarmSignalInboxEntry(string sourceEventId, DateTimeOffset receivedAtUtc)
    {
        SourceEventId = sourceEventId;
        ReceivedAtUtc = receivedAtUtc;
    }
}
