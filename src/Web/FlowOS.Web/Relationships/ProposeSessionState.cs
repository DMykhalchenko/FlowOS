// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Scheduling;

namespace FlowOS.Web.Relationships;

// D52-X63m — what a profile or a calendar day already knows: «Кому» and «Коли». The person can change both.
public sealed record ProposePrefill(PlatformActorId? Teacher, SeekDays Days = SeekDays.None, PartsOfDay Parts = PartsOfDay.None);

/// <summary>
/// Whether the sheet «Запропонувати заняття» (D52-X29, boards ProposePick / ProposeSheet) is up. One per circuit, like HelpSheetState: the pill in «Меню → Навчання»
/// opens it, and the sheet mounted once in the shell root draws it. The launcher closes when the pill is pressed, so the sheet cannot live inside it.
/// </summary>
public sealed class ProposeSessionState
{
    public event Action? Changed;

    public bool IsOpen { get; private set; }

    public ProposePrefill? Prefill { get; private set; }

    public void Open() => Open(null);

    public void Open(ProposePrefill? prefill)
    {
        if (IsOpen)
            return;
        Prefill = prefill;
        IsOpen = true;
        Changed?.Invoke();
    }

    public void Close()
    {
        if (!IsOpen)
            return;
        IsOpen = false;
        Changed?.Invoke();
    }

    /// <summary>
    /// D52-X29b — «Коли зручно» is a weekday and a time, a wish for a regular class. The request's window is the NEXT such moment, strictly after now, in the clock the
    /// app shows: the same weekday and time asked again the same week is the same window, so it is refused as a duplicate (INV-REL-008), not stored twice.
    /// </summary>
    public static DateTimeOffset NextWindow(StudioTime time, DayOfWeek day, TimeOnly at)
    {
        var now = time.UtcNow;
        var today = time.Today;
        var ahead = ((int)day - (int)today.DayOfWeek + 7) % 7;
        var candidate = time.FromWallClock(today.AddDays(ahead).Add(at.ToTimeSpan()));
        return candidate > now ? candidate : time.FromWallClock(today.AddDays(ahead + 7).Add(at.ToTimeSpan()));
    }
}
