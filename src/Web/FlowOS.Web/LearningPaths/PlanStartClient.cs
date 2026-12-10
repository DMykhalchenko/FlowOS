// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Taxonomy;
using FlowOS.Modules.CRM.Application.Commands;
using FlowOS.Modules.LearningPaths.Application.Commands;
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using FlowOS.Modules.LearningPaths.Domain.Aggregates;
using FlowOS.Modules.Relationships.Application.Commands;
using FlowOS.Web.Booking;
using FlowOS.Web.Localization;
using ClientOrigin = FlowOS.Modules.CRM.Domain.ValueObjects.ClientOrigin;

namespace FlowOS.Web.LearningPaths;

/// <summary>How a step of a public plan closes (D52-J5), as the visitor reads it: «вручну», «будь-яке заняття з віньяси», «серія · вт, чт 19:00».</summary>
public enum PublicStepClosing
{
    Manual = 0,
    Discipline = 1,
    Series = 2,
}

/// <summary>A step of a public plan. <see cref="SeriesWhen"/> is null when the series has no class ahead any more.</summary>
public sealed record PublicPlanStepView(string Title, PublicStepClosing Closing, string? DisciplineName, string? SeriesWhen);

/// <summary>A published plan on /p or /s (boards PublicProfilePlans, PublicPlanStart). Names no student — <see cref="StudentCount"/> is a count.</summary>
public sealed record PublicPlanView(
    Guid Id,
    string Slug,
    string Title,
    PathForm Form,
    string? DisciplineName,
    // The discipline's element (wood, fire…) for the row's dot, as the owner's own list draws it; null when the plan names no discipline.
    string? DisciplineElement,
    int LevelCount,
    int? HoursGoalMinutes,
    int StudentCount,
    IReadOnlyList<PublicPlanStepView> Steps);

public interface IPlanStartClient
{
    Task<IReadOnlyList<PublicPlanView>> GetPlansAsync(PlanOwner owner, CancellationToken cancellationToken);

    /// <summary>
    /// D52-J (#12528): the signed-in visitor starts a published plan by themselves and gets the id of their enrolment in it. A plan they are already
    /// on answers that enrolment, so «Почати» pressed twice lands on the same card in «Навчання».
    /// </summary>
    Task<Guid> StartAsync(PlanOwner owner, Guid planId, PlatformActorId student, CancellationToken cancellationToken);
}

// ADR-0014: one child scope per operation. The rule of who may be on a plan is the domain's (Enrollment.Enrol: published, not someone else's personal
// plan, not your own); what is composed HERE is what LearningPaths may not reach: the studio's CRM client of this person, and the teacher–student edge.
internal sealed class PlanStartClient(
    IServiceScopeFactory scopeFactory,
    IPlanSeriesClient series,
    IDisciplineTaxonomyReader taxonomy,
    ILinkedClientCommandLookup linkedClient) : IPlanStartClient
{
    public async Task<IReadOnlyList<PublicPlanView>> GetPlansAsync(PlanOwner owner, CancellationToken cancellationToken)
    {
        IReadOnlyList<PublicPlanDto> plans;
        await using (var scope = scopeFactory.CreateAsyncScope())
        {
            plans = await scope.ServiceProvider.GetRequiredService<GetPublicPlansQueryHandler>()
                .HandleAsync(new GetPublicPlansQuery(owner), cancellationToken).ConfigureAwait(false);
        }

        if (plans.Count == 0)
            return [];

        var when = plans.Any(p => p.Steps.Any(s => s.SeriesId is not null))
            ? (await series.GetAsync(owner, null, cancellationToken).ConfigureAwait(false)).ToDictionary(o => o.SeriesId, o => o.When)
            : [];
        var entries = taxonomy.GetAll();
        string? Name(string? key) => key is null ? null : DisciplineDisplayName.Resolve(key, entries);
        string? Element(string? key) => key is not null && taxonomy.TryGetElement(key, out var element) ? element.ToLowerInvariant() : null;

        return [.. plans.Select(p => new PublicPlanView(
            p.Id, p.Slug, p.Title, p.Form, Name(p.DisciplineKey), Element(p.DisciplineKey), p.LevelCount, p.HoursGoalMinutes, p.StudentCount,
            [.. p.Steps.Select(s => new PublicPlanStepView(
                s.Title,
                s.SeriesId is not null ? PublicStepClosing.Series : s.DisciplineKey is not null ? PublicStepClosing.Discipline : PublicStepClosing.Manual,
                Name(s.DisciplineKey),
                s.SeriesId is { } id && when.TryGetValue(id, out var line) ? line : null))]))];
    }

    public async Task<Guid> StartAsync(PlanOwner owner, Guid planId, PlatformActorId student, CancellationToken cancellationToken)
    {
        if (owner.Kind == PlanOwnerKind.Practitioner && owner.Id == student.Value)
            throw new InvalidOperationException(DomainErrorCodes.Enrollment.CannotEnrolInOwnPlan);

        await using var scope = scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;

        // Before anything is written for the person: a plan that was unpublished between the sheet and the tap, or a personal plan (it is made on the
        // student's card, never started from the public page), is refused here, so the studio is not left with a client «план» on no plan (#12553 review).
        var path = await sp.GetRequiredService<ILearningPathRepository>()
            .FindAsync(new LearningPathId(planId), owner, cancellationToken).ConfigureAwait(false);
        if (path is not { Status: LearningPathStatus.Published })
            throw new InvalidOperationException(DomainErrorCodes.Enrollment.PathNotPublished);
        if (path.IsPersonal)
            throw new InvalidOperationException(DomainErrorCodes.Enrollment.NotYourPlan);

        // A studio's plan is followed by the studio's client of this person: found, linked by a confirmed e-mail, or created — the same rule a first
        // booking uses (DEC-032: the person's own act is the consent). A teacher's plan is the person's own.
        var subject = owner.Kind == PlanOwnerKind.Studio
            ? EnrollmentSubject.OfClient((await sp.GetRequiredService<ResolveOrCreateLinkedClientHandler>()
                .HandleAsync(await linkedClient.ForAsync(owner.TenantId!.Value, student, ClientOrigin.LearningPlan, cancellationToken).ConfigureAwait(false), cancellationToken)
                .ConfigureAwait(false)).Value)
            : EnrollmentSubject.OfActor(student);

        // «Почати» pressed twice lands on the same card in «Навчання»: a plan the person is already on answers that enrolment. Two presses racing past
        // this read meet the handler's `already_enrolled`, which the sheet says in words.
        var existing = await sp.GetRequiredService<IEnrollmentRepository>()
            .FindActiveAsync(new LearningPathId(planId), subject, cancellationToken).ConfigureAwait(false);
        var enrollmentId = existing is not null
            ? existing.Id.Value
            : (await sp.GetRequiredService<EnrolStudentHandler>()
                .HandleAsync(new EnrolStudentCommand(owner, new LearningPathId(planId), subject), cancellationToken).ConfigureAwait(false)).EnrollmentId;

        // D52-J6: a student who started a teacher's plan is the teacher's student («Учні · N») — the edge a booking would have opened. Idempotent.
        if (owner.Kind == PlanOwnerKind.Practitioner)
        {
            await sp.GetRequiredService<EstablishTeacherEdgeHandler>()
                .HandleAsync(new EstablishTeacherEdgeCommand(new PlatformActorId(owner.Id), student), cancellationToken).ConfigureAwait(false);
        }

        return enrollmentId;
    }
}
