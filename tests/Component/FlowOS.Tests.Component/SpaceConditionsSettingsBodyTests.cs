// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Platform.Application.Places;
using FlowOS.Modules.Platform.Infrastructure.Catalogue;
using FlowOS.Web.Admin;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared.Settings;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FlowOS.Tests.Component;

public sealed class SpaceConditionsSettingsBodyTests : FlowOSTestContext
{
    private static readonly PlaceAmenityDto _generator = new("power.generator", 6, null, null, null, null, null, null);
    private static readonly PlaceAmenityDto _shelter = new("safety.shelter", null, null, null, "подвір'я", 2, "PauseAndShelter", null, 45);
    private static readonly PlaceAmenityDto _shower = new("comfort.shower", null, null, null, null, null, null, null);
    private static readonly OwnAmenityDto _cat = new("Кіт Барсик", null);

    private static readonly ICatalogueReader _catalogue = JsonCatalogueReader.FromJson(
        [File.ReadAllText(Path.Combine(RepositoryRoot(), "config", "disciplines", "taxonomy.json")), File.ReadAllText(Path.Combine(RepositoryRoot(), "config", "catalogues", "amenities.json"))]);

    private readonly IStudioSettingsClient _client = Substitute.For<IStudioSettingsClient>();
    private readonly List<(IReadOnlyList<PlaceAmenityDto> Amenities, IReadOnlyList<OwnAmenityDto> Own)> _saved = [];
    private bool _fail;

    public SpaceConditionsSettingsBodyTests()
    {
        Services.AddSingleton<IStudioSettingsClient>(_client);
        Services.AddSingleton<ICatalogueReader>(_catalogue);
        ViewAs(AppFacet.Host);
        _client.GetConditionsAsync(Arg.Any<TenantId>(), Arg.Any<CancellationToken>())
            .Returns(new SpaceConditionsDto([_generator, _shelter, _shower], [_cat], [], [], null, []));
        _client.SetAmenitiesAsync(Arg.Any<TenantId>(), Arg.Any<string>(), Arg.Any<IReadOnlyList<PlaceAmenityDto>>(), Arg.Any<IReadOnlyList<OwnAmenityDto>>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                if (_fail)
                    throw new TimeoutException("store");

                _saved.Add((call.ArgAt<IReadOnlyList<PlaceAmenityDto>>(2), call.ArgAt<IReadOnlyList<OwnAmenityDto>>(3)));
                return Task.CompletedTask;
            });
    }

    [Fact]
    public void TheEditor_ShowsWhatIsMarked_TheShelterAmongThem()
    {
        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(["power.generator", "safety.shelter", "comfort.shower"], Marked(cut));
            Assert.Contains("Кіт Барсик", cut.Find(".scs-pill--own").TextContent);
        });
    }

    [Fact]
    public void ATap_SavesTheWholeSet_WithTheShelterCarriedThrough()
    {
        var cut = RenderBody();
        cut.WaitForElement("button.scs-pill");

        Pill(cut, "comfort.shower").Click();

        cut.WaitForAssertion(() =>
        {
            var (amenities, own) = Assert.Single(_saved);
            Assert.Equal([_generator, _shelter], amenities);
            Assert.Equal([_cat], own);
            Assert.Equal(["power.generator", "safety.shelter"], Marked(cut));
        });
    }

    [Fact]
    public void AFailedSave_LeavesThePillAsItWas_AndSaysSo()
    {
        _fail = true;
        var cut = RenderBody();
        cut.WaitForElement("button.scs-pill");

        Pill(cut, "comfort.shower").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.NotEmpty(cut.Find(".scs-msg[role='alert']").TextContent);
            Assert.Equal(["power.generator", "safety.shelter", "comfort.shower"], Marked(cut));
        });
    }

    // #8486 — a second row picked while the first is still being stored was shown as picked and never saved.
    [Fact]
    public void ASecondRowUnderTheName_PickedWhileTheFirstIsBeingSaved_IsSavedToo()
    {
        var first = new TaskCompletionSource();
        var saved = new List<IReadOnlyList<string>>();
        _client.SetUnderNameAsync(Arg.Any<TenantId>(), Arg.Any<string>(), Arg.Any<IReadOnlyList<string>>(), Arg.Any<CancellationToken>())
            .Returns(call =>
            {
                saved.Add(call.Arg<IReadOnlyList<string>>());
                return saved.Count == 1 ? first.Task : Task.CompletedTask;
            });
        var cut = RenderBody();
        cut.WaitForElement(".scs-pill");
        cut.FindAll("button.scs-row")[^1].Click();

        cut.FindAll(".pun-row")[1].Click();
        cut.FindAll(".pun-row")[2].Click();
        Assert.Single(saved);
        first.SetResult();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(2, saved.Count);
            Assert.Equal(["power.generator", "safety.shelter"], saved[1]);
        });
    }

    [Fact]
    public void AnOwnCondition_IsRemovedByItsPill()
    {
        var cut = RenderBody();
        cut.WaitForElement(".scs-pill--own").Click();

        cut.WaitForAssertion(() => Assert.Empty(Assert.Single(_saved).Own));
    }

    [Fact]
    public void TheShelterPill_OpensTheSheet_AndDoneStoresWhatWasTyped()
    {
        var cut = RenderBody();
        cut.WaitForElement(".scs-pill--shelter").Click();

        cut.Find("input[name='premises-shelter-minutes']").Change("5");
        cut.Find(".shs-done").Click();

        cut.WaitForAssertion(() => Assert.Equal(
            _shelter with { ShelterMinutes = 5 }, Assert.Single(_saved).Amenities.Single(a => a.Key == "safety.shelter")));
    }

    [Fact]
    public void AnEmptiedShelter_IsTakenAway()
    {
        var cut = RenderBody();
        cut.WaitForElement(".scs-pill--shelter").Click();

        cut.Find("input[name='premises-shelter-where']").Change("");
        Assert.NotEmpty(cut.Find(".shs-hint").TextContent);
        cut.Find(".shs-done").Click();

        cut.WaitForAssertion(() => Assert.Equal([_generator, _shower], Assert.Single(_saved).Amenities));
    }

    [Theory]
    [InlineData("premises-shelter-minutes", "31")]
    [InlineData("premises-shelter-transfer", "0")]
    public void ANumberTheDomainRefuses_KeepsDoneClosed(string field, string value)
    {
        var cut = RenderBody();
        cut.WaitForElement(".scs-pill--shelter").Click();

        cut.Find($"input[name='{field}']").Change(value);

        Assert.True(cut.Find(".shs-done").HasAttribute("disabled"));
    }

    [Fact]
    public void WhoIsNotAHost_GetsNoEditor()
    {
        ViewAs(AppFacet.Student);

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll(".scs-pill")));
        Assert.NotEmpty(cut.FindAll("[role='alert']"));
    }

    // The pill carries no key; its position in the catalogue order does.
    private static AngleSharp.Dom.IElement Pill(IRenderedComponent<IComponent> cut, string key) =>
        cut.FindAll("button.scs-pill:not(.scs-pill--own)")[Array.IndexOf(Keys(), key)];

    private static string[] Marked(IRenderedComponent<IComponent> cut)
    {
        var keys = Keys();
        return [.. cut.FindAll("button.scs-pill:not(.scs-pill--own)").Select((b, i) => (b, i))
            .Where(x => x.b.GetAttribute("aria-pressed") == "true").Select(x => keys[x.i])];
    }

    private static string[] Keys() => [.. _catalogue.GetGroups(CatalogueKind.Amenity)
        .SelectMany(g => _catalogue.GetAll(CatalogueKind.Amenity).Where(e => e.Group == g.Key))
        .Select(e => e.Key)];

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !Directory.Exists(Path.Combine(directory.FullName, "config", "catalogues")))
            directory = directory.Parent;
        return directory!.FullName;
    }

    private IRenderedComponent<IComponent> RenderBody()
    {
        var state = Task.FromResult(new AuthenticationState(new ClaimsPrincipal(new ClaimsIdentity(
            [new Claim("tenant_id", Guid.NewGuid().ToString())], "test"))));
        return Render<IComponent>(builder =>
        {
            builder.OpenComponent<CascadingValue<Task<AuthenticationState>>>(0);
            builder.AddAttribute(1, "Value", state);
            builder.AddAttribute(2, "ChildContent", (RenderFragment)(b =>
            {
                b.OpenComponent<SpaceConditionsSettingsBody>(0);
                b.CloseComponent();
            }));
            builder.CloseComponent();
        });
    }
}
