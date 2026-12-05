// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Platform.Infrastructure.Subscriptions;

// The limits a subject WITHOUT Pro lives under (DEC-221 item 3, DEC-231). Configuration, not constants: the
// numbers are a commercial decision the owner changes by editing configuration (the stand's environment, read at
// start, so a restart applies it) rather than code, and no handler holds one. The defaults
// below are the ratified ones and apply when the section is absent; the configuration key for the online limit
// says "PerWeek" because the unit is a week (D17-Q1), and a key that said "PerMonth" is what DEC-222 got wrong.
public sealed class PlanQuotaOptions
{
    public const string SectionName = "Platform:PlanQuotas";

    // Halls a studio without Pro may offer for rent (D16-M6).
    public int FreeRentableHalls { get; set; } = 1;

    // Online classes a subject without Pro may hold in a week (D17-Q1, DEC-231).
    public int FreeOnlineClassesPerWeek { get; set; } = 1;

    // Online payments a payee without Pro may take in a calendar month (D52-X66: «20 на місяць»). The limit counts
    // payments, never money: no share of a payment is ever taken (Art. II.3).
    public int FreeOnlinePaymentsPerMonth { get; set; } = 20;

    // Products a shop without Pro may offer at once (D52-X66).
    public int FreeShopProducts { get; set; } = 3;

    // Sites that may embed the booking widget of a space without Pro (D52-X66).
    public int FreeWidgetSites { get; set; } = 1;
}
