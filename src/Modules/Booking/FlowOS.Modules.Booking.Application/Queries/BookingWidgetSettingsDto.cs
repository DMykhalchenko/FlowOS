// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.Booking.Domain.ValueObjects;

namespace FlowOS.Modules.Booking.Application.Queries;

// InkHex is derived from ColourHex (WidgetColour) — carried so no reader re-derives the contrast rule.
public sealed record BookingWidgetSettingsDto(
    IReadOnlyList<string> Origins,
    string ColourHex,
    string InkHex,
    WidgetFirstStep FirstStep);
