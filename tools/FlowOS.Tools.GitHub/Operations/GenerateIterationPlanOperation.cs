using FlowOS.Tools.GitHub.Common;
using FlowOS.Tools.GitHub.Delivery.Models;

namespace FlowOS.Tools.GitHub.Operations;

public sealed record GenerateIterationPlanCommand(
    IReadOnlyList<IterationCandidate> Candidates,
    int CapacityLimit);

public sealed class GenerateIterationPlanOperation
{
    public Result<IterationPlan> Execute(GenerateIterationPlanCommand command)
    {
        if (command.CapacityLimit < 0)
            return Result<IterationPlan>.Failure("CapacityLimit must be zero or greater.");

        var selected = new List<IterationCandidate>();
        var overflow = new List<IterationCandidate>();
        int used = 0;

        foreach (var candidate in command.Candidates.OrderBy(c => c.Rank))
        {
            if (used + candidate.SizePoints <= command.CapacityLimit)
            {
                selected.Add(candidate);
                used += candidate.SizePoints;
            }
            else
            {
                overflow.Add(candidate);
            }
        }

        return Result<IterationPlan>.Success(new IterationPlan
        {
            Selected = selected,
            Overflow = overflow,
            TotalSelectedPoints = used,
            CapacityLimit = command.CapacityLimit,
        });
    }
}
