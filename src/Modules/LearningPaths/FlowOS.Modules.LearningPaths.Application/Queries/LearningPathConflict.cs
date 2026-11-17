// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Concurrency;

namespace FlowOS.Modules.LearningPaths.Application.Queries;

// ADR-0029 — what a LearningPaths repository's SaveChangesAsync throws (as an InvalidOperationException message) when another writer changed the
// same plan between the load and the save. The plan carries an xmin row version because «the form is fixed from the first enrolment» is a rule
// about two writers: a teacher changing the form and a student's first enrolment both write the plan row, and without the version the form
// change could commit against a plan that was already enrolled into. The command runs again from a fresh load and answers against the winner.
public static class LearningPathConflict
{
    public const string Code = "learning_path.conflict";

    public static Task<T> RunAsync<T>(Func<Task<T>> attempt)
        => OptimisticConflict.RunAsync(Code, attempt);
}
