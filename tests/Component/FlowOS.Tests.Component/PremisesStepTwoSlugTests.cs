// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Web.Admin;
using FlowOS.Web.Components.Pages.Practitioner;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// DEC-414 (board NewSpace2): the address of a space is a row that follows the name; the field opens by a tap, and by itself only when the derived address cannot be taken.
public sealed class PremisesStepTwoSlugTests : FlowOSTestContext
{
    private readonly PremisesWizardHostTests.FakePremisesClient _premises = new();
    private string _name = string.Empty;
    private string _slug = string.Empty;

    public PremisesStepTwoSlugTests() => Services.AddSingleton<IPremisesClient>(_premises);

    private IRenderedComponent<PremisesStepTwo> Render() =>
        Render<PremisesStepTwo>(p => p
            .Add(c => c.TenantId, TenantId.New())
            .Add(c => c.Name, _name).Add(c => c.NameChanged, v => { _name = v; })
            .Add(c => c.Slug, _slug).Add(c => c.SlugChanged, v => { _slug = v; }));

    [Fact]
    public async Task TheAddress_FollowsTheName_InCyrillic_AndIsARowNotAField()
    {
        var cut = Render();

        await cut.InvokeAsync(() => cut.Find("input.lf-input").Change("Простір Дихання"));

        Assert.Equal("prostir-dykhannia", _slug);
        Assert.Empty(cut.FindAll("input[name=premises-slug]"));
        Assert.Single(cut.FindAll("[data-testid=premises-slug-row]"));
    }

    [Fact]
    public async Task OnceEditedByHand_TheAddressStopsFollowingTheName()
    {
        var cut = Render();
        await cut.InvokeAsync(() => cut.Find("input.lf-input").Change("Простір"));
        await cut.InvokeAsync(() => cut.Find("[data-testid=premises-slug-row]").Click());

        await cut.InvokeAsync(() => cut.FindAll("input.lf-input")[1].Change("my-own"));
        await cut.InvokeAsync(() => cut.FindAll("input.lf-input")[0].Change("Зовсім інша назва"));

        Assert.Equal("my-own", _slug);
    }

    [Fact]
    public async Task ATakenDerivedAddress_OpensTheField_WithTheReasonAndAFreeOneInOneTap()
    {
        _premises.Taken.Add("dykhannia");
        var cut = Render();

        await cut.InvokeAsync(() => cut.Find("input.lf-input").Change("Дихання"));

        Assert.NotEmpty(cut.FindAll("input[name=premises-slug], input.lf-input").Skip(1));
        Assert.Single(cut.FindAll("[data-testid=premises-slug-reason]"));
        Assert.Contains("dykhannia-2", cut.Find("[data-testid=premises-slug-suggest]").TextContent);

        await cut.InvokeAsync(() => cut.Find("[data-testid=premises-slug-suggest]").Click());

        Assert.Equal("dykhannia-2", _slug);
        Assert.Empty(cut.FindAll("[data-testid=premises-slug-reason]"));
        Assert.Single(cut.FindAll("[data-testid=premises-slug-row]"));
    }

    // The positive half of the two above: a free address never opens the field by itself.
    [Fact]
    public async Task AFreeDerivedAddress_KeepsTheRowClosed()
    {
        var cut = Render();

        await cut.InvokeAsync(() => cut.Find("input.lf-input").Change("Дихання"));

        Assert.Single(cut.FindAll("[data-testid=premises-slug-row]"));
        Assert.Empty(cut.FindAll("[data-testid=premises-slug-reason]"));
    }

    [Fact]
    public async Task ANameThatDerivesToNothing_OpensTheField()
    {
        var cut = Render();

        await cut.InvokeAsync(() => cut.Find("input.lf-input").Change("日本語"));

        Assert.Empty(cut.FindAll("[data-testid=premises-slug-row]"));
    }
}
