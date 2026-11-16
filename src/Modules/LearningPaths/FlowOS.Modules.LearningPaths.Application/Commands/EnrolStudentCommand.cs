// SPDX-License-Identifier: Apache-2.0
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;

namespace FlowOS.Modules.LearningPaths.Application.Commands;

public sealed record EnrolStudentCommand(PlanOwner Owner, LearningPathId LearningPathId, EnrollmentSubject Subject);

public sealed class EnrolStudentHandler
{
    private readonly ILearningPathRepository _pathRepository;
    private readonly IEnrollmentRepository _enrollmentRepository;

    public EnrolStudentHandler(
        ILearningPathRepository pathRepository,
        IEnrollmentRepository enrollmentRepository)
    {
        _pathRepository = pathRepository;
        _enrollmentRepository = enrollmentRepository;
    }

    public Task<StudentEnrollmentView> HandleAsync(EnrolStudentCommand command, CancellationToken cancellationToken)
        => LearningPathConflict.RunAsync(async () =>
        {
            // A plan another owner holds reads as absent, and absent keeps the key it always had. Whether a
            // FOUND plan is enrollable (Published, subject kind, own plan) is the domain's call, in Enrol.
            var path = await _pathRepository.FindAsync(command.LearningPathId, command.Owner, cancellationToken).ConfigureAwait(false)
                ?? throw new InvalidOperationException("enrollment.path_not_published");

            // Enrol runs BEFORE the duplicate lookup so an unpublished plan reports path_not_published even to
            // a client who already holds an enrolment in it — the order this handler had before DEC-146 (item 5 is DEC-154's).
            var enrollment = Enrollment.Enrol(path, command.Subject, DateTimeOffset.UtcNow);
            var existing = await _enrollmentRepository
                .FindActiveAsync(command.LearningPathId, command.Subject, cancellationToken)
                .ConfigureAwait(false);
            if (existing is not null)
                throw new InvalidOperationException("enrollment.already_enrolled");

            // The first enrolment also stamps the plan (FirstEnrolledAt) — the same context, so one save writes both, and the plan's row version
            // refuses it if a form change committed in between; the retry then reloads the plan as it now is.
            await _enrollmentRepository.AddAsync(enrollment, cancellationToken).ConfigureAwait(false);
            await _enrollmentRepository.SaveChangesAsync(cancellationToken).ConfigureAwait(false);

            return StudentEnrollmentView.From(enrollment);
        });
}
