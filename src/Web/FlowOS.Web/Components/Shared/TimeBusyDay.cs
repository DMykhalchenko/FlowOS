// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Web.Components.Shared;

/// <summary>What is taken on ONE of the days a time is for (D52-X42, #10828 layer 3e): the day's own label («пт 16.10», null when there is only one day) and its stretches. A series of dates passes one of these
/// per chosen day, so a chip can be struck when the hall is taken on ANY day and the line under the chips can say on how many and which.</summary>
public sealed record TimeBusyDay(string? Label, IReadOnlyList<TimeBusySpan> Spans);
