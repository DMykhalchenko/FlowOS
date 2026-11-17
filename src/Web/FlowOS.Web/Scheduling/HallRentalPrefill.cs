// SPDX-License-Identifier: Apache-2.0
using System.Globalization;

namespace FlowOS.Web.Scheduling;

// #8046 — «Одразу створити заняття» on the rental sheet (board BookHall): the event wizard opens as the teacher's own class in the hall just asked for, at the time asked.
// The server still decides whether the rental covers the class when it is saved; the wizard only starts from what the sheet knew.
public static class HallRentalPrefill
{
    public static string Href(Guid studioTenantId, Guid hallId, DateTimeOffset start, int minutes) =>
        $"/admin/schedule/new?rentalStudio={studioTenantId}&rentalHall={hallId}&at={Uri.EscapeDataString(start.UtcDateTime.ToString("O", CultureInfo.InvariantCulture))}&minutes={minutes.ToString(CultureInfo.InvariantCulture)}";

    // null when the query does not name a whole rental window, so the page keeps its own default.
    public static EventWizardModel? TryCreate(string? studio, string? hall, string? at, string? minutes, StudioTime studioTime, DateTimeOffset nowUtc)
    {
        if (!Guid.TryParse(studio, out var studioId) || !Guid.TryParse(hall, out var hallId)
            || !DateTimeOffset.TryParse(at, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var start)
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
