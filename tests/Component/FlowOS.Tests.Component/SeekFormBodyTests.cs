// SPDX-License-Identifier: Apache-2.0
using Bunit;
using FlowOS.BuildingBlocks.Domain.Catalogue;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Components.Pages.Public;
using FlowOS.Web.Relationships;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

/// <summary>#14038 — the app's half of the form «Шукаю»: the site's view over the reader, for a person who is signed in.</summary>
public sealed class SeekFormBodyTests : FlowOSTestContext
{
    private static readonly Guid Actor = Guid.NewGuid();
    private static readonly Guid Id = Guid.NewGuid();
    private static readonly SeekRequestDraft Chosen = new("Hatha", SessionFormat.Group, SeekDays.Tuesday, PartsOfDay.Evening, null, null, null);
    private static readonly SeekFormView Form = new(SeekTargetKind.Space, "lotus", "Lotus Space", "Podil", "logo.webp", [new("Hatha", "Хатха")]);

    private readonly ISeekFormReader _seek = Substitute.For<ISeekFormReader>();
    private readonly List<Guid> _sent = [];

    public SeekFormBodyTests()
    {
        Services.AddSingleton(_seek);
        Services.AddSingleton<ICityReference>(FlowOS.Modules.Platform.Infrastructure.Catalogue.JsonCityReference.FromJson(SeekPlacesTests.Table));
    }

    private IRenderedComponent<SeekFormBody> Open(SeekRequestDraft? start, SeekTargetKind kind = SeekTargetKind.Space, Guid? sent = null) =>
        Render<SeekFormBody>(p => p.Add(c => c.ActorId, Actor).Add(c => c.Kind, kind).Add(c => c.Slug, kind == SeekTargetKind.General ? "" : "lotus")
            .Add(c => c.Start, start).Add(c => c.Sent, sent).Add(c => c.MediaHost, "https://flowos.test").Add(c => c.OnSent, (Guid id) => _sent.Add(id)));

    private void Found() => _seek.FindAsync(SeekTargetKind.Space, "lotus", Arg.Any<CancellationToken>()).Returns(Form);

    private Task<Guid?> Sending() => _seek.SendAsync(new PlatformActorId(Actor), Arg.Any<SeekTargetKind>(), Arg.Any<string>(), Arg.Any<SeekRequestDraft>(), Arg.Any<CancellationToken>());

    private int Sends => _seek.ReceivedCalls().Count(c => c.GetMethodInfo().Name == nameof(ISeekFormReader.SendAsync));

    [Fact]
    public void APress_SendsTheChoiceOnce_AndHandsItsIdToThePage()
    {
        Found();
        Sending().Returns(Id);
        var cut = Open(Chosen);
        Assert.Equal("https://flowos.test/media/logo.webp", cut.Find("img").GetAttribute("src"));

        cut.Find(".skf-key").Click();

        Assert.Equal([Id], _sent);
        _seek.Received(1).SendAsync(new PlatformActorId(Actor), SeekTargetKind.Space, "lotus", Chosen, Arg.Any<CancellationToken>());
        Assert.Empty(cut.FindAll(".skf-key"));
    }

    [Fact]
    public void WhatIsMissing_IsSaid_AndNothingIsSent()
    {
        Found();
        var cut = Open(Chosen with { Format = null });

        cut.Find(".skf-key").Click();

        Assert.Single(cut.FindAll("#skf-format-err"));
        Assert.Equal(0, Sends);
    }

    [Fact]
    public void AnotherLink_IsAFormOfItsOwn_WithNothingSaidOfTheLast()
    {
        Found();
        var cut = Open(null);
        cut.Find(".skf-key").Click();
        Assert.Single(cut.FindAll("#skf-format-err"));

        cut.Render(p => p.Add(c => c.Kind, SeekTargetKind.General).Add(c => c.Slug, ""));

        Assert.NotEmpty(cut.FindAll(".skf-chip"));
        Assert.Empty(cut.FindAll("#skf-format-err"));
    }

    [Fact]
    public void ARefusalAndALostAnswer_KeepTheChoice_AndItCanBeSentAgain()
    {
        Found();
        Sending().Returns<Guid?>(_ => throw new InvalidOperationException("relationships.seek_request_limit"), _ => throw new HttpRequestException("down"), _ => Id);
        var cut = Open(Chosen);

        cut.Find(".skf-key").Click();
        var limit = cut.Find("[role=alert]").TextContent.Trim();
        cut.Find(".skf-key").Click();
        var lost = cut.Find("[role=alert]").TextContent.Trim();
        Assert.NotEqual(limit, lost);
        Assert.Equal("true", cut.FindAll(".skf-chip").Single(c => c.TextContent.Trim() == "Хатха").GetAttribute("aria-pressed"));
        cut.Find(".skf-key").Click();

        Assert.Equal([Id], _sent);
    }

    [Fact]
    public void WhatWasSent_IsReadBack_AndStandsInPlaceOfTheForm()
    {
        Found();
        _seek.GetSentAsync(new PlatformActorId(Actor), SeekTargetKind.Space, "lotus", Id, Arg.Any<CancellationToken>()).Returns(new SeekRequestSent(Chosen, new DateTimeOffset(2027, 1, 31, 0, 0, 0, TimeSpan.Zero)));

        var cut = Open(null, sent: Id);

        Assert.Empty(cut.FindAll(".skf-chip"));
        Assert.Contains("Хатха", cut.Markup, StringComparison.Ordinal);
    }

    [Fact]
    public void AFailedRead_IsNotCalledUnknown_AndIsReadAgain()
    {
        _seek.FindAsync(SeekTargetKind.Space, "lotus", Arg.Any<CancellationToken>()).Returns<SeekFormView?>(_ => throw new HttpRequestException("down"), _ => null);
        var cut = Open(null);
        Assert.Empty(cut.FindAll(".skf"));

        cut.Find("button").Click();

        Assert.Equal("This page does not exist.", cut.Find(".skf-lede").TextContent);
    }

    [Fact]
    public void TheGeneralForm_AsksNobody_AndDropsAPlaceItDoesNotKnow()
    {
        Sending().Returns(Id);
        var cut = Open(Chosen with { City = "atlantis" }, SeekTargetKind.General);

        cut.Find(".skf-key").Click();

        Assert.Single(cut.FindAll("#skf-city-err"));
        Assert.Equal(0, Sends);
        Assert.DoesNotContain(_seek.ReceivedCalls(), c => c.GetMethodInfo().Name == nameof(ISeekFormReader.FindAsync));
    }
}
