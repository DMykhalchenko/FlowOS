// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Booking;

namespace FlowOS.Web.Components.Shared;

// What «Зберегти на наступний раз?» stands at. The page holds it, so the block keeps its place when the page is drawn anew.
public sealed class AfterBookingState
{
    internal (PlatformActorId Actor, Guid Slot)? For { get; private set; }
    internal List<AfterBookingRow> Rows { get; } = [];
    internal HashSet<AfterBookingRow> Unticked { get; } = [];
    internal List<AfterBookingRow> Saved { get; } = [];
    internal bool NotSaved { get; set; }
    internal bool Closed { get; set; }

    internal void Start(PlatformActorId actor, Guid slot)
    {
        For = (actor, slot);
        Rows.Clear();
        Unticked.Clear();
        Saved.Clear();
        NotSaved = false;
        Closed = false;
    }
}
