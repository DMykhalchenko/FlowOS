// SPDX-License-Identifier: Apache-2.0
namespace FlowOS.Modules.CRM.Infrastructure.Persistence;

// The mark «done» of a one-time backfill that runs at startup (the first is ClientOriginBackfillJob, #8286 step 2b): a job that fills a column once, from facts read in other modules, must not run
// again on the second start — by then a row left empty on purpose could be filled from a later fact the rule never meant. Infrastructure only: it is no aggregate and no read model, and it says
// what the run found (Summary) so the numbers outlive the log.
public sealed class BackfillRun
{
    public string Name { get; private set; } = string.Empty;
    public DateTimeOffset CompletedAtUtc { get; private set; }
    public string Summary { get; private set; } = string.Empty;

    private BackfillRun() { }

    public BackfillRun(string name, DateTimeOffset completedAtUtc, string summary)
    {
        Name = name;
        CompletedAtUtc = completedAtUtc;
        Summary = summary;
    }
}
