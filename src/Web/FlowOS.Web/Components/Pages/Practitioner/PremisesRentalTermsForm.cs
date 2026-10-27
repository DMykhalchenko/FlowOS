// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using FlowOS.Modules.Leasing.Application.Commands;
using FlowOS.Modules.Leasing.Domain.Rentals;

namespace FlowOS.Web.Components.Pages.Practitioner;

// #8274 (slice 5b-5) — what step 5 of the premises wizard holds, turned into the form Leasing takes. Prices are whole hryvnias in the fields and kopecks in the form; an empty
// evening price is the hour price (the board's «no evening»), over an evening window that every open day contains. The domain asks again at the save — this only refuses what
// it can see, so «Створити» is not offered for a form the domain would send back.
public static class PremisesRentalTermsForm
{
    // `rentable` false is «Без оренди»: the row still exists (a hall with no row follows the studio's default, which may be for rent), and it is saved whatever was typed —
    // prices that are not valid count as none, hours that are not valid as no hours, a free-cancel window that is not valid as the default — so the key never does nothing silently.
    // For a rentable form the step must be valid; an evening price is read only while the hours leave an evening (otherwise its field is not on screen and it is the hour price).
    public static bool TryBuild(
        string hourPrice,
        string eveningPrice,
        PremisesHoursChoice hours,
        IReadOnlySet<Guid> freeFor,
        ConfirmationMode confirmation,
        string freeCancel,
        bool rentable,
        out RentalTermsForm form)
    {
        form = default!;

        var hoursOk = hours.IsValid;
        var cancelOk = PremisesStepFive.IsValidFreeCancel(freeCancel);
        if (rentable && (!hoursOk || !cancelOk))
            return false;

        var spans = hoursOk ? hours.ToSpans() : [];
        var window = RentalTerms.EveningWindowWithin(RentalHours.Of(spans.Select(d => (d.Day, d.FromMinutes, d.ToMinutes))));
        var hourOk = PremisesStepFive.IsValidPrice(hourPrice);
        var eveningFilled = window is not null && !string.IsNullOrEmpty(eveningPrice);
        var eveningOk = eveningFilled && PremisesStepFive.IsValidPrice(eveningPrice);
        if (rentable && (!hourOk || (eveningFilled && !eveningOk)))
            return false;

        var hourKopecks = hourOk ? Kopecks(hourPrice) : 0;
        var eveningKopecks = eveningOk ? Kopecks(eveningPrice) : hourKopecks;
        var (eveningFrom, eveningToMinutes) = window ?? (RentalTerms.DefaultEveningFrom, RentalTerms.DefaultEveningToMinutes);

        form = new RentalTermsForm(
            null, hourKopecks, eveningKopecks, eveningFrom, eveningToMinutes, false, confirmation.ToString(),
            cancelOk ? int.Parse(freeCancel, NumberStyles.None, CultureInfo.InvariantCulture) : int.Parse(PremisesStepFive.DefaultFreeCancel, CultureInfo.InvariantCulture),
            [.. freeFor], spans, rentable, RentalTerms.DefaultMinimumMinutes);
        return true;
    }

    private static long Kopecks(string hryvnias) => long.Parse(hryvnias, NumberStyles.None, CultureInfo.InvariantCulture) * 100;
}
