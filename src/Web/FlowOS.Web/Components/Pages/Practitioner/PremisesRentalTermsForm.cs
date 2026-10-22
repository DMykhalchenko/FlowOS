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
    // `rentable` false is «Без оренди»: the row still exists (a hall with no row follows the studio's default, which may be for rent), and prices that were not filled count as none.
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

        if (!hours.IsValid || !PremisesStepFive.IsValidFreeCancel(freeCancel))
            return false;

        var hourOk = PremisesStepFive.IsValidPrice(hourPrice);
        var eveningFilled = !string.IsNullOrEmpty(eveningPrice);
        if ((rentable && !hourOk) || (eveningFilled && !PremisesStepFive.IsValidPrice(eveningPrice)))
            return false;

        var hourKopecks = hourOk ? Kopecks(hourPrice) : 0;
        var eveningKopecks = eveningFilled ? Kopecks(eveningPrice) : hourKopecks;
        var spans = hours.ToSpans();
        var window = RentalTerms.EveningWindowWithin(RentalHours.Of(spans.Select(d => (d.Day, d.FromMinutes, d.ToMinutes))))
            ?? (RentalTerms.DefaultEveningFrom, RentalTerms.DefaultEveningToMinutes);

        form = new RentalTermsForm(
            null, hourKopecks, eveningKopecks, window.Item1, window.Item2, false, confirmation.ToString(),
            int.Parse(freeCancel, NumberStyles.None, CultureInfo.InvariantCulture), [.. freeFor], spans, rentable);
        return true;
    }

    private static long Kopecks(string hryvnias) => long.Parse(hryvnias, NumberStyles.None, CultureInfo.InvariantCulture) * 100;
}
