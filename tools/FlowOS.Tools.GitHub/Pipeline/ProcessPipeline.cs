using FlowOS.Tools.GitHub.Process;

namespace FlowOS.Tools.GitHub.Pipeline;

/// <summary>
/// Collect findings, apply SafeToApply fixes, and return a classified result.
/// Operations use this as their single path for detect → classify → apply.
/// </summary>
public sealed class ProcessPipeline
{
    private readonly List<(ProcessFinding Finding, Func<CancellationToken, Task>? Fix)> _entries = [];

    public ProcessPipeline Add(ProcessFinding finding, Func<CancellationToken, Task>? fix = null)
    {
        _entries.Add((finding, fix));
        return this;
    }

    public ProcessPipeline Add(string code, string message, ProcessFindingClass @class, string? field = null, string? fix = null, Func<CancellationToken, Task>? autoFix = null)
        => Add(new ProcessFinding(code, message, @class, field, fix), autoFix);

    public async Task<ProcessPipelineResult> RunAsync(CancellationToken cancellationToken, bool dryRun = false)
    {
        var applied = new List<ProcessFinding>();
        var pendingConfirm = new List<ProcessFinding>();
        var manualOnly = new List<ProcessFinding>();

        foreach (var (finding, fix) in _entries)
        {
            switch (finding.Class)
            {
                case ProcessFindingClass.SafeToApply when fix is not null:
                    if (!dryRun)
                        await fix(cancellationToken).ConfigureAwait(false);
                    applied.Add(finding);
                    break;

                case ProcessFindingClass.SafeToApply:
                    applied.Add(finding);
                    break;

                case ProcessFindingClass.RequiresConfirm:
                    pendingConfirm.Add(finding);
                    break;

                default:
                    manualOnly.Add(finding);
                    break;
            }
        }

        return new ProcessPipelineResult(applied, pendingConfirm, manualOnly);
    }
}
