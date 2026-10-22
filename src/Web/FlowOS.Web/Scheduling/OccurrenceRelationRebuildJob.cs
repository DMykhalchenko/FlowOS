// SPDX-License-Identifier: Apache-2.0
using Microsoft.Extensions.Logging;

namespace FlowOS.Web.Scheduling;

// DEC-377 / #8294 — the start-up switch for OccurrenceRelationRebuilder. Does nothing unless the mode is named; an unknown mode is logged and
// ignored rather than guessed at, because a rebuild is not something to run on a typo.
internal static class OccurrenceRelationRebuildJob
{
    public const string Check = "check";
    public const string Rebuild = "rebuild";

    public static async Task RunAsync(string? mode, OccurrenceRelationRebuilder rebuilder, ILogger logger, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(mode))
            return;

        var commit = mode.Trim().ToLowerInvariant() switch
        {
            Rebuild => true,
            Check => false,
            _ => (bool?)null,
        };
        if (commit is null)
        {
            logger.LogWarning("Occurrence relations: unknown mode {Mode}, expected '{Check}' or '{Rebuild}' — nothing was run", mode, Check, Rebuild);
            return;
        }

        var report = await rebuilder.RunAsync(commit.Value, cancellationToken).ConfigureAwait(false);
        logger.LogInformation(
            "Occurrence relations {Mode}: {RowsBefore} rows before, {RowsAfter} after; missing {Missing}, extra {Extra}, changed {Changed}; replayed {Replayed}, failed {Failed}; in sync {InSync}; committed {Committed}",
            mode, report.RowsBefore, report.RowsAfter, report.Missing, report.Extra, report.Changed, report.Replayed, report.Failed, report.InSync, report.Committed);
    }
}
