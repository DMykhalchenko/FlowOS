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
            .Select(g => new DisciplineQuality(
                g.Key,
                SaturationStep(g.Sum(e => e.EffectiveDelta)),
                GlowStep(g.Count())))
            .OrderBy(q => q.DisciplineName)
            .ToList();
    }
}

public sealed record DisciplineQuality(string DisciplineName, int SaturationStep, int GlowStep);
