// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.Practitioner.Domain.TrustLedger;

// Derived on read only — neither saturation nor glow is ever stored (INV-TRUST-002, INV-TRUST-006).
// Thresholds are fixed; formula spec lives in docs/product/discipline-taxonomy.md §Practice qualities encoding spec.
public static class PracticeQualitiesDeriver
{
    private static readonly decimal[] SaturationThresholds = [0m, 3m, 10m, 25m, 50m, 100m];
    private static readonly int[] GlowThresholds = [0, 2, 5, 10, 20, 40];

    public static int SaturationStep(decimal balancePerDiscipline)
    {
        var step = 0;
        for (var i = 0; i < SaturationThresholds.Length; i++)
        {
            if (balancePerDiscipline >= SaturationThresholds[i]) step = i;
            else break;
        }
        return step;
    }

    public static int GlowStep(int repetitionCount)
    {
        var step = 0;
        for (var i = 0; i < GlowThresholds.Length; i++)
        {
            if (repetitionCount >= GlowThresholds[i]) step = i;
            else break;
        }
        return step;
    }

    public static IReadOnlyList<DisciplineQuality> Derive(IReadOnlyList<TrustLedgerEntry> entries)
    {
        return entries
            .Where(e => e.DisciplineName is not null)
            .GroupBy(e => e.DisciplineName!)
            .Select(g =>
            {
                // Signed, and no clamp (#4030). The clamp that stood here claimed §5's floor, which is
                // on Довіра — the one public number — not on a self-only lens (DEC-037). It was also
                // arithmetically inert: SaturationThresholds[0] is 0m, so a negative sum already yields
                // step 0, exactly as a zero sum does, and HasPartialBalance already requires > 0. So a
                // discipline carrying debt reads as an empty bar either way; removing the clamp changes
                // no pixel, and removes a rationale that stopped being true when carry was ruled.
                var balance = g.Sum(e => e.EffectiveDelta);
                var satStep = SaturationStep(balance);
                return new DisciplineQuality(
                    g.Key,
                    satStep,
                    GlowStep(g.Count()),
                    balance > 0 && satStep == 0);
            })
            .OrderBy(q => q.DisciplineName)
            .ToList();
    }
}

// HasPartialBalance: balance > 0 but below SaturationThresholds[1] — renders a muted partial bar
// without triggering the trust-light (which requires SaturationStep >= 1, i.e. balance >= 3).
public sealed record DisciplineQuality(
    string DisciplineName,
    int SaturationStep,
    int GlowStep,
    bool HasPartialBalance);
