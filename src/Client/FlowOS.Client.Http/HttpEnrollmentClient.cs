// SPDX-License-Identifier: Apache-2.0
using System.Net.Http.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using FlowOS.Web.FirstParty;
using FlowOS.Web.LearningPaths;

namespace FlowOS.ClientHttp;

// «Мої плани» over /api/me/plans (#13921). Neither the person nor the owner of the plan is sent: the server takes both from the token.
public sealed class HttpEnrollmentClient(HttpClient http) : IEnrollmentClient, IPlanStepsReader
{
    private const string Root = "/api/me/plans";

    public Task<IReadOnlyList<StudentEnrollmentSummary>> GetEnrollmentsForActorAsync(PlatformActorId actorId, CancellationToken cancellationToken) =>
        AskAsync<IReadOnlyList<StudentEnrollmentSummary>>(HttpMethod.Get, Root, cancellationToken);

    public Task<EnrollmentProgressView> GetProgressAsync(PlanOwner owner, Guid enrollmentId, CancellationToken cancellationToken) =>
        AskAsync<EnrollmentProgressView>(HttpMethod.Get, $"{Root}/{enrollmentId}", cancellationToken);

    public Task<EnrollmentProgressView> MarkStepCompleteAsync(PlanOwner owner, Guid enrollmentId, Guid stepId, CancellationToken cancellationToken) =>
        AskAsync<EnrollmentProgressView>(HttpMethod.Post, $"{Root}/{enrollmentId}/steps/{stepId}/complete", cancellationToken);

    public Task<EnrollmentProgressView> WithdrawAsync(PlanOwner owner, Guid enrollmentId, CancellationToken cancellationToken) =>
        AskAsync<EnrollmentProgressView>(HttpMethod.Post, $"{Root}/{enrollmentId}/withdraw", cancellationToken);

    public async Task<IReadOnlyList<PublishedStepDto>?> GetStepsAsync(PlanOwner owner, Guid learningPathId, CancellationToken cancellationToken) =>
        await AskAsync<IReadOnlyList<PublishedStepDto>>(HttpMethod.Get, $"/api/me/plan-paths/{learningPathId}/steps", cancellationToken).ConfigureAwait(false);

    // Enrolling is the teacher's and the studio's work, and the app has no screen of theirs.
    public Task<StudentEnrollmentView> EnrolAsync(TenantId tenantId, Guid learningPathId, Guid clientId, CancellationToken cancellationToken) => throw OnTheWeb();

    public Task<StudentEnrollmentView> EnrolIntoTeacherPlanAsync(PlatformActorId teacherId, Guid learningPathId, PlatformActorId studentId, CancellationToken cancellationToken) => throw OnTheWeb();

    public Task<IReadOnlyList<StudentEnrollmentView>> GetStudentEnrollmentsAsync(TenantId tenantId, Guid clientId, CancellationToken cancellationToken) => throw OnTheWeb();

    private static NotSupportedException OnTheWeb() => new("Enrolling students is done on the web.");

    private async Task<T> AskAsync<T>(HttpMethod method, string path, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, path);
        using var response = await http.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
            throw await FirstPartyErrors.ReadAsync(response, cancellationToken).ConfigureAwait(false);

        return await response.Content.ReadFromJsonAsync<T>(FirstPartyJson.Options, cancellationToken).ConfigureAwait(false)
            ?? throw new HttpRequestException($"{path} answered with nothing.");
    }
}
