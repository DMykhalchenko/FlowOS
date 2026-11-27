using FlowOS.Web.Components.Shared;
using Microsoft.AspNetCore.Components;

namespace FlowOS.Tests.Component;

public sealed class AssistRowTests : FlowOSTestContext
{
    [Fact]
    public void Renders_AsLink_WithTitleContextDetail_WhenHrefSet()
    {
        var cut = Render<AssistRow>(p => p
            .Add(x => x.Icon, "plus")
            .Add(x => x.Title, "Додати клієнта")
            .Add(x => x.Context, "CRM")
            .Add(x => x.Detail, "учень або без акаунту")
            .Add(x => x.Href, "/admin/crm/new"));

        var link = cut.Find("a.asr");
        Assert.Equal("/admin/crm/new", link.GetAttribute("href"));
        Assert.Equal("Додати клієнта", cut.Find(".asr-title").TextContent);
        Assert.Equal("CRM", cut.Find(".asr-ctx").TextContent);
        Assert.Contains("учень", cut.Find(".asr-detail").TextContent);
    }

    [Fact]
    public void Renders_AsButton_AndInvokesOnClick_WhenOnClickSet()
    {
        var clicked = false;
        var cut = Render<AssistRow>(p => p
            .Add(x => x.Icon, "plus")
            .Add(x => x.Title, "Додати подію")
            .Add(x => x.Menu, true)
            .Add(x => x.OnClick, EventCallback.Factory.Create(this, () => clicked = true)));

        var button = cut.Find("button.asr");
        Assert.Equal("dialog", button.GetAttribute("aria-haspopup"));
        Assert.Empty(cut.FindAll("a.asr"));

        button.Click();
        Assert.True(clicked);
    }

    [Fact]
    public void Renders_AsSubmitButton_WhenSubmitSet()
    {
        // #2760 — the third row-law verb: a row that submits the surrounding <form method="post">.
        // It must be a real type="submit" (posts pre-interactive), and never a link or a plain button.
        var cut = Render<AssistRow>(p => p
            .Add(x => x.Icon, "role-teacher")
            .Add(x => x.Title, "Стати викладачем")
            .Add(x => x.Submit, true));

        var button = cut.Find("button.asr");
        Assert.Equal("submit", button.GetAttribute("type"));
        Assert.Empty(cut.FindAll("a.asr"));
    }

    private static readonly RenderFragment ChangeButton = b =>
    {
        b.OpenElement(0, "button");
        b.AddAttribute(1, "class", "settings-edit");
        b.AddContent(2, "Змінити");
        b.CloseElement();
    };

    [Fact]
    public void Trailing_ReplacesChevron_AndRendersControl()
    {
        var cut = Render<AssistRow>(p => p
            .Add(x => x.Icon, "mail")
            .Add(x => x.Title, "Email")
            .Add(x => x.Detail, "student@studio.com")
            .Add(x => x.Trailing, ChangeButton));

        Assert.Empty(cut.FindAll(".asr-chev"));            // chevron replaced by the trailing control
        Assert.Equal("Змінити", cut.Find(".asr-trailing button.settings-edit").TextContent);
    }

    [Fact]
    public void Trailing_WithoutNavigation_RendersStaticRow_NotLinkOrButtonWrapper()
    {
        var cut = Render<AssistRow>(p => p
            .Add(x => x.Icon, "mail")
            .Add(x => x.Title, "Email")
            .Add(x => x.Trailing, ChangeButton));

        Assert.Empty(cut.FindAll("a.asr"));                // the ROW itself is not navigable...
        Assert.Empty(cut.FindAll("button.asr"));
        Assert.Contains("asr--static", cut.Find("div.asr").GetAttribute("class"));
        Assert.NotNull(cut.Find(".asr-trailing button"));  // ...only the trailing control is interactive
    }

    [Fact]
    public void NoTrailing_RendersChevron()
    {
        var cut = Render<AssistRow>(p => p
            .Add(x => x.Icon, "plus")
            .Add(x => x.Title, "Додати")
            .Add(x => x.Href, "/x"));

        Assert.NotNull(cut.Find(".asr-chev"));
        Assert.Empty(cut.FindAll(".asr-trailing"));
    }

    // #8759 — the row is drawn by the board that owns its surface: Security for settings, Main for «Створити».
    [Fact]
    public void SettingsVariant_CarriesTheSettingsClass_AndTheSmallIcon()
    {
        var cut = Render<AssistRow>(p => p
            .Add(x => x.Icon, "phone")
            .Add(x => x.Title, "Телефон")
            .Add(x => x.Variant, "Settings")
            .Add(x => x.Href, "/x"));

        Assert.Contains("asr--settings", cut.Find(".asr").ClassList);
        Assert.Equal("18", cut.Find(".asr-av svg").GetAttribute("width"));
    }

    // #11551, board NotifTypes — the row of «Окремі сповіщення» has no disc; its detail stays plain text (what lets it wrap is the variant's stylesheet).
    [Fact]
    public void TypesVariant_DrawsNoAvatar_AndKeepsTheDetail()
    {
        var cut = Render<AssistRow>(p => p
            .Add(x => x.Icon, "bell")
            .Add(x => x.Title, "Оплата")
            .Add(x => x.Detail, "нагадування, незавершена оплата, подарунки")
            .Add(x => x.Variant, "Types")
            .Add(x => x.Trailing, "<span></span>"));

        Assert.Contains("asr--types", cut.Find(".asr").ClassList);
        Assert.Empty(cut.FindAll(".asr-av"));
        Assert.Equal("нагадування, незавершена оплата, подарунки", cut.Find(".asr-detail").TextContent);
    }

    [Fact]
    public void CreateVariant_HasNoChevron_ButARowWithoutAVariantStillDoes()
    {
        var create = Render<AssistRow>(p => p
            .Add(x => x.Icon, "plus")
            .Add(x => x.Title, "Створити заняття")
            .Add(x => x.Variant, "Create")
            .Add(x => x.Href, "/x"));
        var plain = Render<AssistRow>(p => p
            .Add(x => x.Icon, "plus")
            .Add(x => x.Title, "Додати")
            .Add(x => x.Href, "/x"));

        Assert.Contains("asr--create", create.Find(".asr").ClassList);
        Assert.Empty(create.FindAll(".asr-chev"));
        Assert.NotNull(plain.Find(".asr-chev"));
        Assert.Equal("26", plain.Find(".asr-av svg").GetAttribute("width"));
    }
}
