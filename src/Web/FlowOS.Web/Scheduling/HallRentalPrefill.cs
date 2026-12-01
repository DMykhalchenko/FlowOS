// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.BuildingBlocks.Application.Releases;
using Microsoft.AspNetCore.WebUtilities;

namespace FlowOS.Web.Scheduling;

// #8046 — «Одразу створити заняття» on the rental sheet (board BookHall): the event wizard opens as the teacher's own class in the hall just asked for, at the time asked.
// The server still decides whether the rental covers the class when it is saved; the wizard only starts from what the sheet knew.
public static class HallRentalPrefill
{
    private const string Prefix = "/admin/schedule/new?rentalStudio=";

    public static string Href(Guid studioTenantId, Guid hallId, DateTimeOffset start, int minutes) =>
        $"{Prefix}{studioTenantId}&rentalHall={hallId}&at={Uri.EscapeDataString(start.UtcDateTime.ToString("O", CultureInfo.InvariantCulture))}&minutes={minutes.ToString(CultureInfo.InvariantCulture)}";

    // The wizard reads this query only with both flags on: without them the href opens a form that knows nothing of the rental.
    public static bool WizardOpensIt(IReleaseFlagGate releases) =>
        releases.IsEnabled(ReleaseFlags.SchedulingEventWizard) && releases.IsEnabled(ReleaseFlags.SchedulingEventWizardSelf);

    public static bool IsHref(string? href) => href?.StartsWith(Prefix, StringComparison.Ordinal) == true;

    // D52-X45 — a class cannot be made in a rented time that has begun: the wizard would keep its own default and look like an empty new class.
    public static bool IsStillAhead(string href, DateTimeOffset nowUtc) =>
        IsHref(href)
        && QueryHelpers.ParseQuery(href[href.IndexOf('?', StringComparison.Ordinal)..]).TryGetValue("at", out var at)
        && TryReadStart(at.ToString(), out var start)
        && start > nowUtc;

    private static bool TryReadStart(string? at, out DateTimeOffset start) =>
        DateTimeOffset.TryParse(at, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out start);

    // null when the query does not name a whole rental window, so the page keeps its own default.
    public static EventWizardModel? TryCreate(string? studio, string? hall, string? at, string? minutes, StudioTime studioTime, DateTimeOffset nowUtc)
    {
        if (!Guid.TryParse(studio, out var studioId) || !Guid.TryParse(hall, out var hallId)
            || !TryReadStart(at, out var start)
            || !int.TryParse(minutes, NumberStyles.None, CultureInfo.InvariantCulture, out var length) || length is < 30 or > 480
            || start <= nowUtc)
            return null;

        var model = EventWizardModel.CreateDefault(studioTime, nowUtc);
        model.SetOrganiser(EventOrganiser.Self);
        model.SetRental(studioId, hallId);
        var local = studioTime.ToDisplay(start).DateTime;
        model.Date = DateOnly.FromDateTime(local);
        model.Start = TimeOnly.FromDateTime(local);
        model.DurationMinutes = length;
        return model;
    }
}
