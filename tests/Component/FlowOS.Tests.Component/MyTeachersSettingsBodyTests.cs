using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Components.Shared.Settings;
using FlowOS.Web.People;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// #7501 (DEC-283) — «Мої викладачі»: the list, the sheet «Що бачить <ім'я>», the one-way removal, the empty state.
public sealed class MyTeachersSettingsBodyTests : FlowOSTestContext
{
    private static readonly PlatformActorId Maria = new(Guid.Parse("11111111-1111-1111-1111-111111111111"));
    private static readonly PlatformActorId Olena = new(Guid.Parse("22222222-2222-2222-2222-222222222222"));

    private readonly FakeMyTeachersClient _client = new();

    public MyTeachersSettingsBodyTests()
    {
        Services.AddSingleton<IMyTeachersClient>(_client);
        foreach (var module in new[] { "sheet-swipe", "sheet-focus" })
            JSInterop.SetupModule($"./js/{module}.js?v={FlowOS.Web.AssetVersion.Current}").Mode = JSRuntimeMode.Loose;
    }

    // D52-X108 (#13701): this screen is «who sees what», and a teacher known only through a space sees nothing.
    [Fact]
    public void ATeacherKnownOnlyThroughASpace_IsNotListedHere()
    {
        _client.Data = new MyTeachersDto([Teacher(Maria, "Марія Бондар"), Teacher(Olena, "Олена Коваль") with { ViaSpace = "Простір Дихання" }], []);

        var cut = RenderBody();

        cut.WaitForElement($"[data-teacher='{Maria.Value}']");
        Assert.Empty(cut.FindAll($"[data-teacher='{Olena.Value}']"));
    }

    [Fact]
    public void NoTeachersAndNoSpaces_ShowsTheEmptyState_WithTwoWaysAndOneAction()
    {
        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("Nobody yet", Text(cut));
            Assert.Equal(2, cut.FindAll(".mt-steps li").Count);
            var action = Assert.Single(cut.FindAll(".mt-action"));
            Assert.Equal("/calendar", action.GetAttribute("href"));
        });
    }

    [Fact]
    public void Rows_SayWhatEachTeacherSees_AndASpaceIsReadOnly()
    {
        _client.Data = new MyTeachersDto(
            [Teacher(Maria, "Марія Бондар", phone: true), Teacher(Olena, "Олена Коваль")],
            [new MySpaceRowDto(Guid.NewGuid(), "Простір Дихання")]);

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(2, cut.FindAll("button.mt-row").Count);
            Assert.Contains("sees your phone", cut.Find("[data-teacher='" + Maria.Value + "']").TextContent);
            Assert.Contains("messages in FlowOS only", cut.Find("[data-teacher='" + Olena.Value + "']").TextContent);
            var space = cut.Find("[data-space]");
            Assert.Equal("div", space.TagName.ToLowerInvariant());
            Assert.Contains("owner and administrators", space.TextContent);
        });
    }

    [Fact]
    public void OpeningARow_PutsTheTeacherInTheUrl()
    {
        _client.Data = new MyTeachersDto([Teacher(Maria, "Марія Бондар", phone: true)], []);
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button.mt-row")));

        cut.Find("button.mt-row").Click();

        Assert.Contains("teacher=" + Maria.Value, Services.GetRequiredService<NavigationManager>().Uri);
    }

    [Fact]
    public void TheSheet_ShowsOnlyTheChannelsTheStudentDisclosed_AndTheOthersAreDisabled()
    {
        _client.Data = new MyTeachersDto([Teacher(Maria, "Марія Бондар", phone: true, email: null)], []);
        Services.GetRequiredService<NavigationManager>().NavigateTo("/settings?teacher=" + Maria.Value);

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            var phone = cut.Find("[data-channel='Phone'] button[role=switch]");
            Assert.Equal("true", phone.GetAttribute("aria-checked"));
            Assert.False(phone.HasAttribute("disabled"));
            Assert.True(cut.Find("[data-channel='Email'] button[role=switch]").HasAttribute("disabled"));
            Assert.Contains("+380 67 ••• 12 45", Text(cut));
            Assert.Contains("always", Text(cut));
        });
    }

    [Fact]
    public void SwitchingAChannelOff_StoresAnOverrideOfNo_AndOnReturnsToTheGlobalValue()
    {
        _client.Data = new MyTeachersDto([Teacher(Maria, "Марія Бондар", phone: true)], []);
        Services.GetRequiredService<NavigationManager>().NavigateTo("/settings?teacher=" + Maria.Value);
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-channel='Phone']")));

        cut.Find("[data-channel='Phone'] button[role=switch]").Click();

        cut.WaitForAssertion(() => Assert.Equal((Maria, TeacherContactDisclosureKind.Phone, (bool?)false), Assert.Single(_client.Writes)));

        _client.Data = new MyTeachersDto([Teacher(Maria, "Марія Бондар", phone: false)], []);
        var again = RenderBody();
        again.WaitForAssertion(() => Assert.Equal("false", again.Find("[data-channel='Phone'] button[role=switch]").GetAttribute("aria-checked")));
        again.Find("[data-channel='Phone'] button[role=switch]").Click();

        again.WaitForAssertion(() => Assert.Equal((Maria, TeacherContactDisclosureKind.Phone, (bool?)null), _client.Writes[^1]));
    }

    [Fact]
    public void TheRemovalSheet_SaysItIsOneWay_AndKeepsTheBookings_UntilConfirmed()
    {
        _client.Data = new MyTeachersDto([Teacher(Maria, "Марія Бондар", phone: true)], []);
        Services.GetRequiredService<NavigationManager>().NavigateTo("/settings?teacher=" + Maria.Value + "&remove=1");

        var cut = RenderBody();

        cut.WaitForAssertion(() =>
        {
            var text = Text(cut);
            Assert.Contains("Remove from my teachers?", text);
            Assert.Contains("Your bookings stay", text);
            Assert.Contains("only with a new booking", text);
            Assert.Empty(_client.Removed);
        });
    }

    [Fact]
    public void ConfirmingTheRemoval_RemovesTheTeacher_AndLeavesTheUrlPlace()
    {
        _client.Data = new MyTeachersDto([Teacher(Maria, "Марія Бондар", phone: true)], []);
        Services.GetRequiredService<NavigationManager>().NavigateTo("/settings?teacher=" + Maria.Value + "&remove=1");
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-action=confirm-remove]")));

        _client.Data = new MyTeachersDto([], []);
        cut.Find("[data-action=confirm-remove]").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(Maria, Assert.Single(_client.Removed));
            var uri = Services.GetRequiredService<NavigationManager>().Uri;
            Assert.DoesNotContain("teacher=", uri);
            Assert.DoesNotContain("remove=", uri);
        });
    }

    [Fact]
    public void CancellingTheRemoval_ChangesNothing()
    {
        _client.Data = new MyTeachersDto([Teacher(Maria, "Марія Бондар", phone: true)], []);
        Services.GetRequiredService<NavigationManager>().NavigateTo("/settings?teacher=" + Maria.Value + "&remove=1");
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-action=cancel-remove]")));

        cut.Find("[data-action=cancel-remove]").Click();

        Assert.Empty(_client.Removed);
        Assert.DoesNotContain("remove=", Services.GetRequiredService<NavigationManager>().Uri);
    }

    [Fact]
    public void ARefusedRemoval_ShowsAnErrorInTheSheet_AndTheTeacherStays()
    {
        _client.Data = new MyTeachersDto([Teacher(Maria, "Марія Бондар", phone: true)], []);
        _client.FailWrites = true;
        Services.GetRequiredService<NavigationManager>().NavigateTo("/settings?teacher=" + Maria.Value + "&remove=1");
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-action=confirm-remove]")));

        cut.Find("[data-action=confirm-remove]").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Contains("The contact with this teacher is closed", Text(cut));
            Assert.Contains("teacher=", Services.GetRequiredService<NavigationManager>().Uri);
        });
    }

    [Fact]
    public void AFailedLoad_OffersARetry()
    {
        _client.FailReads = true;
        var cut = RenderBody();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("[data-action=retry]")));

        _client.FailReads = false;
        _client.Data = new MyTeachersDto([Teacher(Maria, "Марія Бондар")], []);
        cut.Find("[data-action=retry]").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("button.mt-row")));
    }

    [Theory]
    [InlineData("+380671231245", "+380 67 ••• 12 45")]
    [InlineData("0671234567", "0671234567")]
    public void MaskPhone_KeepsTheOperatorAndTheLastFourDigits(string phone, string expected) =>
        Assert.Equal(expected, MyTeacherShareSheet.MaskPhone(phone));

    private static MyTeacherRowDto Teacher(PlatformActorId id, string name, bool phone = false, string? email = "student@example.com") =>
        new(id, name, null, DisclosedPhone: "+380671231245", DisclosedEmail: email, PhoneVisible: phone, EmailVisible: false);

    private static string Text(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut) =>
        string.Concat(cut.Nodes.Select(n => n.TextContent)).Replace(' ', ' ');

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderBody()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Student"),
            new Claim("platform_actor_id", Guid.NewGuid().ToString()),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<MyTeachersSettingsBody>());
    }

    private sealed class FakeMyTeachersClient : IMyTeachersClient
    {
        public MyTeachersDto Data { get; set; } = new([], []);
        public bool FailReads { get; set; }
        public bool FailWrites { get; set; }
        public List<(PlatformActorId Teacher, TeacherContactDisclosureKind Channel, bool? Show)> Writes { get; } = [];
        public List<PlatformActorId> Removed { get; } = [];

        public Task<MyTeachersDto> GetAsync(PlatformActorId studentId, CancellationToken cancellationToken) =>
            FailReads ? throw new InvalidOperationException("boom") : Task.FromResult(Data);

        public Task<MyTeacherCardDto> GetCardAsync(PlatformActorId studentId, PlatformActorId teacherId, CancellationToken cancellationToken) =>
            Task.FromResult(new MyTeacherCardDto(0, null, null));

        public Task SetDisclosureAsync(PlatformActorId studentId, PlatformActorId teacherId, TeacherContactDisclosureKind channel, bool? show, CancellationToken cancellationToken)
        {
            if (FailWrites) throw new InvalidOperationException("relationships.channel_closed");
            Writes.Add((teacherId, channel, show));
            return Task.CompletedTask;
        }

        public Task RemoveAsync(PlatformActorId studentId, PlatformActorId teacherId, CancellationToken cancellationToken)
        {
            if (FailWrites) throw new InvalidOperationException("relationships.channel_closed");
            Removed.Add(teacherId);
            return Task.CompletedTask;
        }
    }

    [Fact]
    public void ASpace_ShowsItsLogo()
    {
        _client.Data = new MyTeachersDto([Teacher(Maria, "Марія Бондар")], [new MySpaceRowDto(Guid.NewGuid(), "Простір Дихання", LogoRef: "logo.abc")]);

        var cut = RenderBody();

        cut.WaitForAssertion(() => Assert.StartsWith("/media/logo.abc", cut.Find(".mt-avatar--space img").GetAttribute("src"), StringComparison.Ordinal));
    }
}
