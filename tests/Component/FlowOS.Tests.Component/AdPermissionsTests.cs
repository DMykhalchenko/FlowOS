// SPDX-License-Identifier: Apache-2.0
using System.Globalization;
using Bunit;
using FlowOS.Modules.ContentHub.Application.Queries;
using FlowOS.Modules.ContentHub.Domain.Aggregates;
using FlowOS.Web.Components.Pages.Public;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.ContentHub;
using FlowOS.Web.Integrations;
using FlowOS.Web.Localization;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Localization;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #13976 — the head of the privacy policy: only a browser whose events still wait sees it, and «Вимкнути» switches off one recipient at a time.
public sealed class AdPermissionsTests : FlowOSTestContext
{
    private static readonly Guid Visitor = Guid.NewGuid();
    private static readonly AdPermissionRow Space = new("space:1", "Простір Дихання", new DateTimeOffset(2026, 10, 18, 22, 0, 0, TimeSpan.Zero));
    private static readonly AdPermissionRow Teacher = new("teacher:2", "Марія Бондар", new DateTimeOffset(2026, 10, 17, 9, 0, 0, TimeSpan.Zero));

    private readonly FakeAdPermissionsClient _client = new();
    private readonly BunitJSModuleInterop _module;

    public AdPermissionsTests()
    {
        Services.AddSingleton<IAdPermissionsClient>(_client);
        _module = JSInterop.SetupModule($"./js/ad-privacy.js?v={FlowOS.Web.AssetVersion.OfScript("ad-privacy")}");
        _module.Mode = JSRuntimeMode.Loose;
    }

    private IRenderedComponent<AdPermissions> Open(params AdPermissionRow[] rows)
    {
        _client.Rows.AddRange(rows);
        _module.Setup<Guid?>("known").SetResult(Visitor);
        return Render<AdPermissions>();
    }

    [Fact]
    public void ABrowserWithoutAKey_SeesNothing_AndNothingIsRead()
    {
        _client.Rows.Add(Space);

        var cut = Render<AdPermissions>();

        Assert.Empty(cut.FindAll(".adp"));
        Assert.Empty(_client.Listed);
    }

    [Fact]
    public void AKeyWithNoPermissionInForce_SeesNothing()
    {
        var cut = Open();

        Assert.Equal(Visitor, Assert.Single(_client.Listed));
        Assert.Empty(cut.FindAll(".adp"));
    }

    [Fact]
    public void EachRecipient_HasARow_WithTheKyivDayItEnds()
    {
        var cut = Open(Space, Teacher);

        var rows = cut.FindAll(".adp-row");
        Assert.Equal(["Простір Дихання", "Марія Бондар"], rows.Select(r => r.QuerySelector(".adp-name")!.TextContent));
        Assert.Contains("19", rows[0].QuerySelector(".adp-until")!.TextContent, StringComparison.Ordinal);
    }

    [Fact]
    public void WithdrawingOneOfTwo_PutsItsSentenceInItsPlace_AndLeavesTheOther()
    {
        var cut = Open(Space, Teacher);

        cut.FindAll(".adp-row button")[0].Click();

        cut.WaitForAssertion(() => Assert.Contains("Простір Дихання", cut.Find(".adp-said").TextContent, StringComparison.Ordinal));
        Assert.Equal((Visitor, "space:1"), Assert.Single(_client.Withdrawn));
        Assert.Equal("Марія Бондар", Assert.Single(cut.FindAll(".adp-row .adp-name")).TextContent);
        Assert.Equal("adp-row", cut.Find(".adp-said").NextElementSibling!.ClassName);
        _module.VerifyNotInvoke("forget");
        // The window of that space's page shows its switch off too.
        Assert.Equal("space:1", Assert.Single(_module.VerifyInvoke("turnOff").Arguments));
    }

    [Fact]
    public void WithdrawingTheLast_LeavesOnlyTheSentence_AndTheBrowserForgetsItsKey()
    {
        var cut = Open(Space);

        cut.Find(".adp-row button").Click();

        cut.WaitForAssertion(() => _module.VerifyInvoke("forget"));
        Assert.Empty(cut.FindAll(".adp-row"));
        Assert.Single(cut.FindAll(".adp-copy"));
        Assert.Single(cut.FindAll(".adp-said"));
    }

    [Fact]
    public void AFailure_SaysSo_AndTheRowStays()
    {
        _client.Failure = new InvalidOperationException("down");
        var cut = Open(Space);

        cut.Find(".adp-row button").Click();

        cut.WaitForAssertion(() => cut.Find("[role=alert]"));
        Assert.Single(cut.FindAll(".adp-row"));
        Assert.Empty(cut.FindAll(".adp-said"));
    }

    [Theory]
    [InlineData("/privacy", LegalDocumentKind.PrivacyPolicy, true)]
    [InlineData("/terms", LegalDocumentKind.TermsOfService, false)]
    public void ItStandsOnThePolicyOnly_BeforeWhatChanged(string route, LegalDocumentKind kind, bool shown)
    {
        _module.Setup<Guid?>("known").SetResult(Visitor);
        _client.Rows.Add(Space);
        var effective = new DateTimeOffset(2026, 8, 3, 0, 0, 0, TimeSpan.Zero);
        var documents = Substitute.For<IPublicLegalDocumentClient>();
        documents.GetPublishedAsync(kind, Arg.Any<string>(), Arg.Any<CancellationToken>(), Arg.Any<int?>())
            .Returns(new PublicLegalDocumentDto(kind, "en", "Document", "## Text", 2, effective, effective, "Changed.", []));
        Services.AddSingleton(documents);
        Services.GetRequiredService<NavigationManager>().NavigateTo(route);

        var cut = Render<LegalDocumentPage>();

        cut.WaitForAssertion(() => cut.Find("[data-testid='legal-changed']"));
        Assert.Equal(shown ? 1 : 0, cut.FindAll(".adp").Count);
        if (shown)
            Assert.Equal("legal-permissions", cut.Find("[data-testid='legal-changed']").PreviousElementSibling!.ClassName);
    }

    // «Що саме передається» opens the section that says it: the id is made from the heading, so a renamed heading moves it.
    [Theory]
    [InlineData("uk", "Хто ще отримує дані")]
    [InlineData("en", "Who else receives data")]
    public void TheLinkOfTheWindow_LeadsToTheSectionOfThatLanguage(string language, string heading)
    {
        var policy = File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "Legal", $"privacy-policy.{language}.md"));
        var id = ContentMarkdown.ToSafeHtmlWithOutline(policy).Outline.Single(o => o.Text == heading).Id;

        var before = CultureInfo.CurrentUICulture;
        try
        {
            CultureInfo.CurrentUICulture = new CultureInfo(language);
            Assert.Equal($"/privacy#{id}", Services.GetRequiredService<IStringLocalizer<PublicResource>>()["AdPrivacy.WhatHref"].Value);
        }
        finally
        {
            CultureInfo.CurrentUICulture = before;
        }
    }
}
