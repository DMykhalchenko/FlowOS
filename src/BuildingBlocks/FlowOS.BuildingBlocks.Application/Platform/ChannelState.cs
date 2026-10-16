// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.BuildingBlocks.Application.Platform;

/// <summary>
/// What the platform says about the right of two people to exchange messages (<see cref="IPlatformWriteBasis"/>).
/// </summary>
public enum ChannelState
{
    /// <summary>No teacher–student edge links the two people, or it was severed: there is no basis.</summary>
    None = 0,

    /// <summary>An edge links them and its channel is open.</summary>
    Open = 1,

    /// <summary>An edge links them but a student closed the teacher's channel. Terminal (INV-REL-007).</summary>
    Revoked = 2,
}
