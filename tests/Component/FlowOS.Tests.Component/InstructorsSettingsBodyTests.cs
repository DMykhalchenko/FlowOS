using Bunit;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Scheduling.Application.Queries;
using FlowOS.Web.Components.Shared.Settings;
using FlowOS.Web.Scheduling;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace FlowOS.Tests.Component;

// #7061 — «Простір → Викладачі»: the instructors as a card grid under one add row, replacing the single link-out row
// of #4764. Delete, end-collaboration and vouch keep their own route, so the body lists and links and saves nothing.
public sealed class InstructorsSettingsBodyTests : FlowOSTestContext
{
    private readonly TenantId _tenant = TenantId.New();
    private readonly IStudioInstructorClient _client = Substitute.For<IStudioInstructorClient>();

    public InstructorsSettingsBodyTests() => Services.AddSingleton(_client);

    private static StudioInstructorDto Instructor(string name, Guid? linkedActorId = null, string? avatarUrl = null) =>
        new(Guid.NewGuid(), name, linkedActorId, avatarUrl);

    private void Returns(params StudioInstructorDto[] instructors) =>
        _client.GetInstructorsAsync(_tenant, Arg.Any<CancellationToken>()).Returns(instructors);

    private IRenderedComponent<InstructorsSettingsBody> RenderBody() =>
        Render<InstructorsSettingsBody>(p => p.Add(c => c.Tenant, _tenant));

    [Fact]
    public void AddRow_LinksToTheNewInstructorForm_EvenWhenThereAreNoInstructors()
    {
        Returns();

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".in-empty")));
        Assert.Equal("/practitioner/instructors/new", cut.FindAll("a.asr")[0].GetAttribute("href"));
    }

    // One call to action: the roster page's «Додати» CTA under its empty state is not copied here. The «Керувати» row
    // stays, though — pending collaboration requests are answered on the roster and are not listed here, so an empty
    // list must still lead there.
    [Fact]
    public void EmptyState_AddsNoSecondCallToAction_ButStillLinksToTheRoster()
    {
        Returns();

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".in-empty")));
        Assert.Empty(cut.FindAll(".in-empty a, .in-empty button"));
        Assert.Empty(cut.FindAll(".in-card"));
        var hrefs = cut.FindAll("a.asr").Select(a => a.GetAttribute("href")).ToList();
        Assert.Equal(["/practitioner/instructors/new", "/practitioner/instructors"], hrefs);
    }

    // The roster has no per-instructor detail, so a card with a target would promise one; the actions that exist
    // (delete, end, vouch) live behind the one «Керувати» row.
    [Fact]
    public void Cards_AreNotLinks_AndTheManageRowLinksToTheRoster()
    {
        Returns(Instructor("Olena"));

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".in-card")));
        Assert.Empty(cut.FindAll(".in-card a"));
        var hrefs = cut.FindAll("a.asr").Select(a => a.GetAttribute("href")).ToList();
        Assert.Equal(["/practitioner/instructors/new", "/practitioner/instructors"], hrefs);
    }

    [Fact]
    public void Caption_SaysWhetherTheInstructorHasAProfile()
    {
        Returns(Instructor("Linked", linkedActorId: Guid.NewGuid()), Instructor("Placeholder"));

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".in-card").Count));
        var captions = cut.FindAll(".in-card")
            .ToDictionary(c => c.QuerySelector(".in-name")!.TextContent, c => c.QuerySelector(".in-caption")!.TextContent);
        Assert.Equal("Collaboration", captions["Linked"]);
        Assert.Equal("No profile", captions["Placeholder"]);
    }

    [Fact]
    public void Cards_AreOrderedByName()
    {
        Returns(Instructor("Tetiana"), Instructor("Anna"), Instructor("Maryna"));

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.Equal(3, cut.FindAll(".in-card").Count));
        var names = cut.FindAll(".in-name").Select(n => n.TextContent).ToList();
        Assert.Equal(["Anna", "Maryna", "Tetiana"], names);
    }

    [Fact]
    public void Avatar_RendersWhenSet_AndAPlaceholderTileWhenNot()
    {
        Returns(Instructor("With", avatarUrl: "/media/a.jpg"), Instructor("Without"));

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll(".in-card").Count));
        Assert.Equal("/media/a.jpg", Assert.Single(cut.FindAll("img.in-avatar")).GetAttribute("src"));
        Assert.Single(cut.FindAll(".in-avatar--placeholder"));
    }

    [Fact]
    public void LoadFailure_ShowsRetry_AndDoesNotPretendTheListIsEmpty()
    {
        _client.GetInstructorsAsync(_tenant, Arg.Any<CancellationToken>())
            .ThrowsAsync(new InvalidOperationException("boom"));

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.Contains("Could not load instructors", cut.Markup));
        Assert.Empty(cut.FindAll(".in-empty"));
    }

    [Fact]
    public void WithoutATenant_NeverQueriesTheClient()
    {
        var cut = Render<InstructorsSettingsBody>();

        Assert.Empty(cut.FindAll(".in-card"));
        _client.DidNotReceiveWithAnyArgs().GetInstructorsAsync(default, default);
    }
}
