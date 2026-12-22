// SPDX-License-Identifier: Apache-2.0
using System.Net;
using System.Text.Json;
using FlowOS.ClientHttp;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.FirstParty;
using Xunit;

namespace FlowOS.Tests.Unit.Client.Http;

public sealed class HttpPublicScheduleClientTests
{
    private static readonly DateTimeOffset From = new(2026, 12, 28, 0, 0, 0, TimeSpan.Zero);

    private static (HttpPublicScheduleClient Client, ScriptedServer Server) Build(HttpStatusCode status, string body)
    {
        var server = new ScriptedServer(_ => ScriptedServer.Json(status, body));
        return (new HttpPublicScheduleClient(new HttpClient(server) { BaseAddress = new Uri("https://flowos.in.ua") }), server);
    }

    [Fact]
    public async Task TheCalendarKeepsEverySlotMemberAndTheTrialOffer()
    {
        var slot = new PublicClassSlot(
            Guid.NewGuid(), "Hatha", From.AddHours(9), From.AddHours(10), 12, 3, PublicClassStatus.Open, 25000, InstructorName: "Ola", HallName: "Big hall",
            Format: "Hybrid", Confidential: true, TrialOfferKind: "Free", Discipline: "yoga", SecondDiscipline: "pilates");
        var trial = new TrialClassPolicyResult(true, default, 5000);
        var (client, server) = Build(HttpStatusCode.OK, JsonSerializer.Serialize(new FirstPartyCalendar("Studio", [slot], trial), FirstPartyJson.Options));

        var (name, slots, offered) = await client.GetPublicCalendarAsync("some studio", From, From.AddDays(7), CancellationToken.None);

        Assert.Equal("Studio", name);
        Assert.Equal(slot, Assert.Single(slots));
        Assert.Equal(trial, offered);
        Assert.StartsWith("/api/me/studios/some%20studio/classes", server.Seen.Single().Path.Replace(" ", "%20"));
    }

    [Fact]
    public async Task AnUnknownStudio_IsTheSameAnswerTheServerImplementationGives()
    {
        var (client, _) = Build(HttpStatusCode.NotFound, "{\"error\":\"not_found\"}");

        var (name, slots, trial) = await client.GetPublicCalendarAsync("none", From, From.AddDays(7), CancellationToken.None);

        Assert.Null(name);
        Assert.Empty(slots);
        Assert.False(trial.Enabled);
    }

    [Fact]
    public async Task AMemberWithNoRoute_RefusesWithoutARequest()
    {
        var (client, server) = Build(HttpStatusCode.OK, "{}");

        await Assert.ThrowsAsync<NotSupportedException>(() => client.GetPublicClassesAsync("s", CancellationToken.None));

        Assert.Empty(server.Seen);
    }
}
