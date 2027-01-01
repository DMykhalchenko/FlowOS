// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.AdsConversions;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared.Settings;
using FlowOS.Web.Integrations;
using FlowOS.Web.Localization;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Localization;
using Xunit;

namespace FlowOS.Tests.Component;

// #13976 layer 2 — the sheet «Конверсії реклами», boards IntegrationsAds*: which state is drawn, what its one key does, and that a refused token stays in the form.
public sealed class AdsConversionsSheetTests : FlowOSTestContext
{
    private const string Dataset = "1234567890123456";
    private static readonly AdsConversionsOwner Owner = new(new PlatformActorId(Guid.NewGuid()), TenantId.New());
    private static readonly AdsConversionsView Connected = new(true, Dataset, new DateTimeOffset(2026, 12, 31, 12, 0, 0, TimeSpan.Zero));

    private readonly List<bool> _changes = [];
    private int _closes;

    private string Text(string key) => Services.GetRequiredService<IStringLocalizer<AdminResource>>()[$"AdsConversions.{key}"];

    private IRenderedComponent<AdsConversionsSheet> Open(FakeAdsConversionsClient client)
    {
        Services.RemoveAll<IAdsConversionsClient>();
        Services.AddSingleton<IAdsConversionsClient>(client);
        return Render<AdsConversionsSheet>(p => p.Add(x => x.Owner, Owner).Add(x => x.OnChanged, c => _changes.Add(c)).Add(x => x.OnClose, () => _closes++));
    }

    private DockKey Key() => Assert.Single(Services.GetRequiredService<ShellDockState>().Current!.Keys!);

    private Task Press(IRenderedComponent<AdsConversionsSheet> cut) => cut.InvokeAsync(() => Key().OnClick.InvokeAsync());

    private static string Title(IRenderedComponent<AdsConversionsSheet> cut) => cut.Find("h2").TextContent;

    [Fact]
    public async Task TheForm_SendsTheTwoValues_AndTheConnectedStateFollows()
    {
        var client = new FakeAdsConversionsClient(enabled: true);
        var cut = Open(client);
        Assert.Contains(Text("Duty"), cut.Markup, StringComparison.Ordinal);
        Assert.Equal("password", cut.Find("[name=ads-token]").GetAttribute("type"));

        cut.Find("[name=ads-dataset-id]").Change(Dataset);
        cut.Find("[name=ads-token]").Change("EAAB");
        await Press(cut);

        Assert.Equal((Owner, Dataset, "EAAB"), Assert.Single(client.Connects));
        Assert.Contains(Dataset, cut.Find("[name=ads-dataset]").TextContent, StringComparison.Ordinal);
        Assert.Contains(Text("NoEvents"), cut.Markup, StringComparison.Ordinal);
        Assert.DoesNotContain("EAAB", cut.Markup, StringComparison.Ordinal);
        Assert.Equal([true], _changes);
    }

    [Fact]
    public void AConnectionThatSentAnEvent_SaysWhen()
    {
        var cut = Open(new FakeAdsConversionsClient(enabled: true, Connected with { LastEventAt = new DateTimeOffset(2026, 12, 31, 12, 20, 0, TimeSpan.Zero) }));

        Assert.Matches("31.*14:20|14:20.*31", cut.Find(".acs-note--last").TextContent);
        Assert.DoesNotContain(Text("NoEvents"), cut.Markup, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(DomainErrorCodes.AdsConversions.TokenRefused, "ads-token")]
    [InlineData(DomainErrorCodes.AdsConversions.MetaUnreachable, "ads-token")]
    [InlineData(DomainErrorCodes.AdsConversions.DatasetIdInvalid, "ads-dataset-id")]
    public async Task ARefusal_StandsUnderItsField_AndTheFormStaysFilled(string code, string field)
    {
        var client = new FakeAdsConversionsClient(enabled: true) { Refusal = code };
        var cut = Open(client);
        cut.Find("[name=ads-dataset-id]").Change(Dataset);
        cut.Find("[name=ads-token]").Change("EAAB");

        await Press(cut);

        Assert.Equal("true", cut.Find($"[name={field}]").GetAttribute("aria-invalid"));
        Assert.True(DomainErrorLocalizer.TryLocalize(code, out var sentence));
        Assert.Equal(sentence, Assert.Single(cut.FindAll(".lf-msg-text")).TextContent);
        Assert.Equal(Dataset, cut.Find("[name=ads-dataset-id]").GetAttribute("value"));
        Assert.Equal("EAAB", cut.Find("[name=ads-token]").GetAttribute("value"));
        Assert.Empty(_changes);
    }

    [Theory]
    [InlineData("acs-how", "HowTitle", 4)]
    [InlineData("acs-terms", "Terms", 8)]
    public async Task HowAndTerms_OpenOverTheForm_AndGoBackWithTheTypedValueKept(string link, string title, int items)
    {
        var cut = Open(new FakeAdsConversionsClient(enabled: true));
        cut.Find("[name=ads-dataset-id]").Change(Dataset);

        cut.Find($".{link}").Click();
        Assert.Equal(Text(title), Title(cut));
        Assert.Equal(items, cut.FindAll("ol li").Count);

        await Press(cut);
        Assert.Equal(Text("Title"), Title(cut));
        Assert.Equal(Dataset, cut.Find("[name=ads-dataset-id]").GetAttribute("value"));
        Assert.Equal(0, _closes);
    }

    [Fact]
    public async Task Replacing_StartsWithTheDatasetAndNoToken_AndTheTermsComeBackToIt()
    {
        var client = new FakeAdsConversionsClient(enabled: true, Connected);
        var cut = Open(client);

        cut.Find(".acs-replace").Click();
        Assert.Equal(Dataset, cut.Find("[name=ads-dataset-id]").GetAttribute("value"));
        Assert.Null(cut.Find("[name=ads-token]").GetAttribute("value"));
        cut.Find(".acs-terms").Click();
        await Press(cut);
        Assert.Equal(Text("Replace"), Title(cut));

        cut.Find("[name=ads-token]").Change("EAABnew");
        Assert.Equal(Text("ReplaceKey"), Key().Label);
        await Press(cut);
        Assert.Equal((Owner, Dataset, "EAABnew"), Assert.Single(client.Connects));
        Assert.Equal(Text("Title"), Title(cut));
    }

    [Fact]
    public async Task Disconnecting_AsksFirst()
    {
        var client = new FakeAdsConversionsClient(enabled: true, Connected);
        var cut = Open(client);

        cut.Find(".acs-disconnect").Click();
        Assert.Empty(client.Disconnects);
        Assert.Equal(Text("DisconnectTitle"), Title(cut));

        await Press(cut);
        Assert.Equal(Owner, Assert.Single(client.Disconnects));
        Assert.NotNull(cut.Find("[name=ads-dataset-id]"));
        Assert.Equal([false], _changes);
    }

    [Fact]
    public async Task ASheetClosedWhileMetaAnswers_LeavesNoKeyOverThePage_AndTheRowStillLearnsTheResult()
    {
        var client = new FakeAdsConversionsClient(enabled: true) { Answer = new TaskCompletionSource() };
        var cut = Open(client);
        cut.Find("[name=ads-dataset-id]").Change(Dataset);
        cut.Find("[name=ads-token]").Change("EAAB");
        var pressed = Press(cut);
        Assert.False(Key().Enabled);

        cut.Instance.Dispose();
        client.Answer.SetResult();
        await pressed;

        Assert.Null(Services.GetRequiredService<ShellDockState>().Current);
        Assert.Equal([true], _changes);
    }

    [Fact]
    public async Task AReadThatFailed_ShowsNoForm_AndTheKeyCloses()
    {
        var cut = Open(new FakeAdsConversionsClient(enabled: true) { FailsToRead = true });

        Assert.Empty(cut.FindAll("[name=ads-token]"));
        Assert.NotNull(cut.Find("[role=alert]"));
        await Press(cut);
        Assert.Equal(1, _closes);
    }
}
