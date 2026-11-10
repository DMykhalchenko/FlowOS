// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Practitioner.Domain.Hiding;

/// <summary>
/// Whether the projection has been seeded by replaying the outbox log (DEC-139 item 8). One row, id 1. Until <see cref="SeededAtUtc"/> is set the projection answers «not ready», and a reader hides everyone.
/// </summary>
public sealed class HidingProjectionState
{
    public const int SingleRowId = 1;

    private HidingProjectionState()
    {
    }

    public int Id { get; private set; } = SingleRowId;

    public DateTimeOffset? SeededAtUtc { get; private set; }
}
