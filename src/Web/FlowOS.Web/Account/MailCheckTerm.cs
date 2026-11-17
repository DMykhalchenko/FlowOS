// SPDX-License-Identifier: Apache-2.0
using FlowOS.Web.Localization;
using Microsoft.Extensions.Localization;

namespace FlowOS.Web.Account;

// #7537 — the «Воно діє …» of the «Перевірте пошту» screen. The term is READ from the Identity token options the
// link is actually issued under, so the sentence cannot drift from the product the day the lifespan changes; a day
// and an hour are named, anything else is given in minutes (an abbreviation, so no plural form can be wrong).
internal static class MailCheckTerm
{
    internal static string Text(TimeSpan lifespan, IStringLocalizer<PublicResource> localizer) =>
        lifespan.Ticks switch
        {
            var t when t == TimeSpan.FromDays(1).Ticks => localizer["CheckMail.Term.Day"].Value,
            var t when t == TimeSpan.FromHours(1).Ticks => localizer["CheckMail.Term.Hour"].Value,
            _ => localizer["CheckMail.Term.Minutes", (int)Math.Round(lifespan.TotalMinutes)].Value,
        };
}
