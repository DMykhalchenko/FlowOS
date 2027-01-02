// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.ClientHttp;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using FlowOS.Web.FirstParty;
using FlowOS.Web.LearningPaths;
using Xunit;

namespace FlowOS.Tests.Unit.Client.Http;

// #14065 — the learning plans of a teacher's or a space's page over HTTP.
public sealed class HttpLearningPlanOffersClientTests
{
    private static readonly PlatformActorId Person = new(Guid.NewGuid());
    private static readonly Guid Plan = Guid.NewGuid();

    private static HttpLearningPlanOffersClient Client(Func<HttpRequestMessage, HttpResponseMessage> answer) =>
        new(new HttpClient(new ScriptedServer(answer)) { BaseAddress = new Uri("https://flowos.in.ua") });

    [Theory]
    [InlineData(PlanPageKind.Teacher, "teachers")]
    [InlineData(PlanPageKind.Space, "spaces")]
    public async Task ThePlans_AreReadBackWhole_FromThePageAsked_AndThePersonIsNotSent(PlanPageKind page, string of)
    {
        IReadOnlyList<PublicPlanView> plans =
        [
            new(Plan, "basics", "Основи", PathForm.Steps, "Віньяса", "fire", 0, null, 8, [new("Дихання", PublicStepClosing.Manual, null, null), new("Вітання", PublicStepClosing.Series, "Віньяса", "вт, чт 19:00")]),
            new(Guid.NewGuid(), "hours", "Години", PathForm.Hours, null, null, 0, 600, 0, []),
        ];
        var asked = "";

        var read = await Client(request =>
        {
            asked = $"{request.Method} {request.RequestUri!.PathAndQuery}";
            return ScriptedServer.Json(HttpStatusCode.OK, Json(plans));
        }).GetAsync(page, "оля 1", Person, CancellationToken.None);

        Assert.Equal($"GET /api/me/catalogue/{of}/%D0%BE%D0%BB%D1%8F%201/learning-plans", asked);
        Assert.Equal(Json(plans), Json(read));
    }

    [Theory]
    [InlineData(PlanPageKind.Teacher, "teachers")]
    [InlineData(PlanPageKind.Space, "spaces")]
    public async Task AStart_IsOfThePlanOfThatPage_AndAnswersTheEnrolment(PlanPageKind page, string of)
    {
        var enrollment = Guid.NewGuid();
        var asked = "";

        var started = await Client(request =>
        {
            asked = $"{request.Method} {request.RequestUri!.PathAndQuery} {request.Content is null}";
            return ScriptedServer.Json(HttpStatusCode.OK, Json(new StartedLearningPlan(enrollment)));
        }).StartAsync(page, "olena", Plan, Person, CancellationToken.None);

        Assert.Equal($"POST /api/me/catalogue/{of}/olena/learning-plans/{Plan}/start True", asked);
        Assert.Equal(enrollment, started!.EnrollmentId);
    }

    [Fact]
    public async Task APageThatIsNotThere_HasNoPlans_AndStartsNone()
    {
        var client = Client(_ => ScriptedServer.Json(HttpStatusCode.NotFound, "{\"error\":\"not_found\"}"));

        Assert.Null(await client.GetAsync(PlanPageKind.Teacher, "nobody", Person, CancellationToken.None));
        Assert.Null(await client.StartAsync(PlanPageKind.Space, "nowhere", Plan, Person, CancellationToken.None));
    }

    [Theory]
    [InlineData(DomainErrorCodes.Enrollment.PathNotPublished)]
    [InlineData(DomainErrorCodes.Enrollment.AlreadyEnrolled)]
    [InlineData(DomainErrorCodes.Enrollment.CannotEnrolInOwnPlan)]
    [InlineData(DomainErrorCodes.Enrollment.NotYourPlan)]
    public async Task ARefusalOfTheDomain_KeepsItsCode(string code)
    {
        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Client(_ => ScriptedServer.Json(HttpStatusCode.Conflict, $"{{\"error\":\"{code}\"}}")).StartAsync(PlanPageKind.Teacher, "olena", Plan, Person, CancellationToken.None));

        Assert.Equal(code, refused.Message);
    }

    private static string Json<T>(T value) => JsonSerializer.Serialize(value, FirstPartyJson.Options);
}
