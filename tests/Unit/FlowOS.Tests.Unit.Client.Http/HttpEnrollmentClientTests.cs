// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.ClientHttp;
using FlowOS.Modules.LearningPaths.Application.Queries;
using FlowOS.Modules.LearningPaths.Domain.ValueObjects;
using FlowOS.Web.FirstParty;
using FlowOS.Web.LearningPaths;
using Xunit;

namespace FlowOS.Tests.Unit.Client.Http;

// #13921 — «Мої плани» over HTTP.
public sealed class HttpEnrollmentClientTests
{
    private static readonly PlatformActorId Anyone = new(Guid.NewGuid());
    private static readonly PlanOwner Teacher = PlanOwner.Practitioner(new PlatformActorId(Guid.NewGuid()));
    private static readonly PlanOwner Space = PlanOwner.Studio(TenantId.New());
    private static readonly Guid Id = Guid.NewGuid();
    private static readonly Guid Step = Guid.NewGuid();
    private static readonly DateTimeOffset Day = new(2027, 1, 4, 0, 0, 0, TimeSpan.Zero);

    private static (HttpEnrollmentClient Client, ScriptedServer Server) Build(HttpStatusCode status, string body = "")
    {
        var server = new ScriptedServer(_ => ScriptedServer.Json(status, body));
        return (new HttpEnrollmentClient(new HttpClient(server) { BaseAddress = new Uri("https://flowos.in.ua") }), server);
    }

    private static string Sent<T>(T value) => JsonSerializer.Serialize(value, FirstPartyJson.Options);

    // A person's own enrolment: its ClientId throws, so writing the record whole is what this proves.
    private static EnrollmentProgressView Progress(string status = "Active") =>
        new(Id, Guid.NewGuid(), Anyone.Value, status, Day, null, [new(Step, true, true, Day), new(Guid.NewGuid(), false, false, null)], EnrollmentSubjectKind.PlatformActor);

    [Fact]
    public async Task TheList_IsReadBackWhole_WhoeverThePlanIsFrom()
    {
        var teachers = new StudentEnrollmentSummary(null, null, Teacher, Id, Guid.NewGuid(), "Скрипка", "Active", Day, null, 0, 0, "Марія Б.", "Levels", "Базовий", 1, 2, 0, null, ["Нульовий", "Базовий"]);
        var spaces = new StudentEnrollmentSummary(Space.Id, "Лотос", Space, Guid.NewGuid(), Guid.NewGuid(), "Медитація", "Completed", Day, Day.AddDays(3), 4, 4, "Лотос", "Hours", HoursMinutes: 90, HoursGoalMinutes: 600);
        var (client, server) = Build(HttpStatusCode.OK, Sent(new[] { teachers, spaces }));

        var read = await client.GetEnrollmentsForActorAsync(Anyone, CancellationToken.None);

        Assert.Equal(Sent(new[] { teachers, spaces }), Sent(read));
        Assert.Equal([Teacher, Space], read.Select(p => p.PlanOwner));
        Assert.Equal((HttpMethod.Get, "/api/me/plans"), (server.Seen.Single().Method, server.Seen.Single().Path));
    }

    [Fact]
    public async Task TheSheet_ReadsTheProgressAndTheSteps()
    {
        var progress = Progress();
        var (reading, asked) = Build(HttpStatusCode.OK, Sent(progress));
        Assert.Equal(Sent(progress), Sent(await reading.GetProgressAsync(Teacher, Id, CancellationToken.None)));
        Assert.Equal($"/api/me/plans/{Id}", asked.Seen.Single().Path);

        var path = Guid.NewGuid();
        var step = new PublishedStepDto(Step, 1, "Вступ", true);
        var (steps, askedSteps) = Build(HttpStatusCode.OK, Sent(new[] { step }));
        Assert.Equal(step, Assert.Single((await steps.GetStepsAsync(Teacher, path, CancellationToken.None))!));
        Assert.Equal($"/api/me/plan-paths/{path}/steps", askedSteps.Seen.Single().Path);
    }

    [Fact]
    public async Task TheChanges_NameThePlanAndTheStep_AndReadTheStateBack()
    {
        var (client, server) = Build(HttpStatusCode.OK, Sent(Progress("Completed")));

        Assert.Equal("Completed", (await client.MarkStepCompleteAsync(Teacher, Id, Step, CancellationToken.None)).Status);
        await client.WithdrawAsync(Teacher, Id, CancellationToken.None);

        Assert.Equal([(HttpMethod.Post, $"/api/me/plans/{Id}/steps/{Step}/complete"), (HttpMethod.Post, $"/api/me/plans/{Id}/withdraw")], server.Seen.Select(s => (s.Method, s.Path)));
    }

    // The sheet says the reason of the domain in words, so its codes arrive as the web's handler throws them.
    [Theory]
    [InlineData("enrollment.not_active")]
    [InlineData("enrollment.step_not_in_path")]
    public async Task ARefusalOfTheDomain_KeepsItsCode(string code)
    {
        var error = await Assert.ThrowsAsync<InvalidOperationException>(() => Build(HttpStatusCode.Conflict, $"{{\"error\":\"{code}\"}}").Client.MarkStepCompleteAsync(Teacher, Id, Step, CancellationToken.None));

        Assert.Equal(code, error.Message);
    }

    [Fact]
    public async Task APlanThatIsNotTheirs_IsAnError()
    {
        var error = await Assert.ThrowsAsync<FirstPartyApiException>(() => Build(HttpStatusCode.NotFound, "{\"error\":\"not_found\"}").Client.GetProgressAsync(Teacher, Id, CancellationToken.None));

        Assert.Equal((HttpStatusCode.NotFound, "not_found"), (error.Status, error.Error));
    }
}
