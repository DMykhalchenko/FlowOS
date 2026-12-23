// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Components.Pages.Public;
using FlowOS.Web.Relationships;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #7415 (boards SpacePropose / DeskSpacePropose) — the sheet «Запит на заняття» over /s. It sends the aggregate's own command through
// ISessionInterestClient: the TEACHER chosen is the addressee, the space is the hint (D19-F3), «Що» / «Коли зручно» / the format travel in
// the note, and a refusal of the dedup or cap rule (INV-REL-008 / -010) is shown, not swallowed.
public sealed class StudioRequestSheetTests : FlowOSTestContext
{
    private static readonly Guid MariaActor = Guid.NewGuid();
    private static readonly Guid OlenaActor = Guid.NewGuid();
    private static readonly Guid SpaceTenant = Guid.NewGuid();
    private static readonly PlatformActorId Viewer = new(Guid.NewGuid());

    private static StudioPublicHome Home(params StudioPublicTeacher[] teachers) => new(
        "Простір Дихання", "demo", null, null, null, null, [], teachers, [], true, null, TenantId: SpaceTenant);

    private readonly IProposeSessionClient _propose = Substitute.For<IProposeSessionClient>();

    private IRenderedComponent<StudioRequestSheet> RenderSheet(FakeInterestClient client, StudioPublicHome home, PlatformActorId? viewer = null)
    {
        Services.AddSingleton<ISessionInterestClient>(client);
        Services.AddSingleton(_propose);
        return Render<StudioRequestSheet>(p => p
            .Add(c => c.Home, home).Add(c => c.Slug, "demo").Add(c => c.Open, true).Add(c => c.ViewerId, viewer ?? Viewer));
    }

    [Fact]
    public void Send_AddressesTheTeacherAndHintsTheSpace_WithTheAnswersInTheNote()
    {
        var client = new FakeInterestClient();
        var cut = RenderSheet(client, Home(new StudioPublicTeacher(Guid.NewGuid(), "Марія Бондар", MariaActor, null, "maria")));

        cut.Find("input[name='request-what']").Change("Інь-йога");
        cut.Find("input[name='request-when']").Change("будні · вечір після 19:00");
        cut.FindAll("button[role='radio']")[1].Click();
        cut.Find(".srs-send").Click();

        var sent = Assert.Single(client.Sent);
        Assert.Equal(Viewer, sent.Student);
        Assert.Equal(new PlatformActorId(MariaActor), sent.Practitioner);
        Assert.Equal(new TenantId(SpaceTenant), sent.StudioHint);
        Assert.Equal(SessionFormat.Individual, sent.Format);
        Assert.StartsWith("Інь-йога · будні · вечір після 19:00 · ", sent.Note);
        Assert.True(sent.Note!.Length > "Інь-йога · будні · вечір після 19:00 · ".Length, "the chosen format is in the note");
        Assert.Contains("Марія Бондар", cut.Find(".srs-done").TextContent);
    }

    // D52-X63l/n: behind the Seek flag the sheet asks days and part of day, sends no date, and the teacher gets the optional words.
    [Fact]
    public async Task WithSeekOn_SendsDaysAndParts_WithNoDate_AndTheWordsInTheNote()
    {
        Services.AddSingleton<IReleaseFlagGate>(new OnlyReleaseFlagGate(ReleaseFlags.RelationshipsSeek));
        var client = new FakeInterestClient();
        var cut = RenderSheet(client, Home(new StudioPublicTeacher(Guid.NewGuid(), "Марія Бондар", MariaActor, null, "maria")));

        cut.Find("input[name='request-what']").Change("Інь-йога");
        cut.Find("textarea[name='request-note']").Input("болить коліно");
        Assert.False(cut.Find(".srs-send").HasAttribute("disabled"));
        cut.Find(".srs-send").Click();
        await _propose.DidNotReceiveWithAnyArgs().SendToTeacherAsync(default, default, default, default, default, default, default!, default);
        Assert.Contains("whc-err", cut.Markup);
        Assert.Equal("true", cut.Find(".whc-days").GetAttribute("aria-describedby") is null ? "false" : "true");
        cut.FindAll(".whc-day")[0].Click();
        cut.FindAll(".whc-part")[2].Click();
        cut.Find(".srs-send").Click();

        await _propose.Received(1).SendToTeacherAsync(Viewer, new PlatformActorId(MariaActor), new SeekWhen(SeekDays.Monday, PartsOfDay.Evening, null),
            SessionFormat.Individual, Arg.Is<string?>(d => d == null), new TenantId(SpaceTenant), Arg.Is<string?>(n => n!.StartsWith("Інь-йога · ") && n.EndsWith(" · болить коліно")), Arg.Any<CancellationToken>());
        Assert.Empty(client.Sent);
        Assert.Empty(cut.FindAll("input[name='request-when']"));
    }

    [Fact]
    public void Send_WithNothingWritten_ShowsTheMissingWhatUnderTheField_AndSendsNothing()
    {
        var client = new FakeInterestClient();
        var cut = RenderSheet(client, Home(new StudioPublicTeacher(Guid.NewGuid(), "Марія Бондар", MariaActor, null, "maria")));

        Assert.False(cut.Find(".srs-send").HasAttribute("disabled"));
        Assert.Empty(cut.FindAll(".lf-msg"));

        cut.Find(".srs-send").Click();

        Assert.Empty(client.Sent);
        Assert.Single(cut.FindAll(".lf-msg"));

        cut.Find("input[name='request-what']").Change("Інь-йога");
        cut.Find(".srs-send").Click();

        Assert.Single(client.Sent);
    }

    [Fact]
    public void Send_ShowsTheTypedRefusal_AndStaysOpen()
    {
        var client = new FakeInterestClient { Refuse = DomainErrorCodes.Relationships.TooManyOpenRequests };
        var cut = RenderSheet(client, Home(new StudioPublicTeacher(Guid.NewGuid(), "Марія Бондар", MariaActor, null, "maria")));

        cut.Find("input[name='request-what']").Change("Інь-йога");
        cut.Find(".srs-send").Click();

        Assert.NotEmpty(cut.Find("[role='alert']").TextContent);
        Assert.Empty(cut.FindAll(".srs-done"));
        Assert.NotNull(cut.Find(".srs-send"));
    }

    [Fact]
    public void Teachers_WithoutAnAccount_AreNotAddressable()
    {
        var home = Home(
            new StudioPublicTeacher(Guid.NewGuid(), "Марія Бондар", MariaActor, null, "maria"),
            new StudioPublicTeacher(Guid.NewGuid(), "Без акаунта", null, null, null));

        var recipients = SessionRequestComposer.Recipients(home);

        Assert.Equal([new SessionRequestRecipient(MariaActor, "Марія Бондар")], recipients);
    }

    [Fact]
    public void NoAddressableTeacher_SaysSoAndOffersNoSendKey()
    {
        var cut = RenderSheet(new FakeInterestClient(), Home(new StudioPublicTeacher(Guid.NewGuid(), "Без акаунта", null, null, null)));

        Assert.NotEmpty(cut.Find(".srs-none").TextContent);
        Assert.Empty(cut.FindAll(".srs-send"));
    }

    [Fact]
    public void Recipients_ListsATeacherOnceAcrossTheStudioAndRentingLists()
    {
        var shared = new StudioPublicTeacher(Guid.NewGuid(), "Олена Коваль", OlenaActor, null, "olena");
        var home = Home(shared) with { RentingTeachers = [shared with { Id = Guid.NewGuid() }] };

        Assert.Single(SessionRequestComposer.Recipients(home));
    }

    [Fact]
    public void Note_JoinsTheFilledAnswers_AndIsCutToTheAggregatesLimit()
    {
        Assert.Equal("Інь-йога · У залі", SessionRequestComposer.Note("  Інь-йога ", " ", "У залі"));
        Assert.Equal(SessionInterestRequest.MaxNoteLength, SessionRequestComposer.Note(new string('я', 900), null, "Онлайн").Length);
    }

    private sealed class FakeInterestClient : ISessionInterestClient
    {
        public List<(PlatformActorId Student, PlatformActorId Practitioner, SessionFormat Format, string? Note, TenantId? StudioHint)> Sent { get; } = [];

        public string? Refuse { get; init; }

        public Task<SessionInterestRequestId> RequestAsync(
            PlatformActorId studentId, PlatformActorId practitionerId, DateTimeOffset windowStartsAt, SessionFormat format,
            string? note, TenantId? studioHint, string? discipline, CancellationToken cancellationToken)
        {
            if (Refuse is not null)
                throw new InvalidOperationException(Refuse);

            Sent.Add((studentId, practitionerId, format, note, studioHint));
            return Task.FromResult(SessionInterestRequestId.New());
        }

        public Task<IReadOnlyList<SessionInterestInboxRow>> GetInboxAsync(PlatformActorId practitionerId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task<IReadOnlyList<SessionInterestInboxRow>> GetOwnAsync(PlatformActorId studentId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task WithdrawAsync(PlatformActorId studentId, SessionInterestRequestId requestId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task AcknowledgeAsync(PlatformActorId practitionerId, SessionInterestRequestId requestId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task DeclineAsync(PlatformActorId practitionerId, SessionInterestRequestId requestId, CancellationToken cancellationToken) => throw new NotSupportedException();

        public Task LinkSessionAsync(PlatformActorId practitionerId, SessionInterestRequestId requestId, Guid sessionId, CancellationToken cancellationToken) => throw new NotSupportedException();
    }
}
