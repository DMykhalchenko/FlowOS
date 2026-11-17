using System.Security.Claims;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Web.Components.Pages.Practitioner;
using FlowOS.Web.Practitioner;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.AspNetCore.Components.Forms;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

public sealed class CreateHallPageTests : FlowOSTestContext
{
    private readonly FakeHostCalendarClient _client = new();
    private readonly Guid _tenantId = Guid.NewGuid();

    public CreateHallPageTests()
    {
        Services.AddSingleton<IHostCalendarClient>(_client);

        // #3336 — the photo field is now a FlowUpload; the canvas crop is the browser's job and a
        // bUnit DOM has none, so the crop's browser half is stubbed (same pattern as
        // PractitionerProfilePageAvatarUploadTests). What is under test is what the PAGE does with
        // what the crop returns.
        JSInterop.Setup<bool>("flowosCrop.begin", _ => true).SetResult(true);
        JSInterop.Setup<string>("flowosCrop.apply", _ => true).SetResult("Y3JvcHBlZA==");
    }

    // #10644 (D16, slice 5b-5) — with the premises-wizard flag on, «Додати зал» is the hall mode of the wizard (it was built and linked from nowhere); with the flag off it is the
    // flat form; and a form that sent the person here with a returnUrl keeps the flat form, because the wizard does not carry the person back.
    private void WizardServices()
    {
        Services.AddSingleton<FlowOS.BuildingBlocks.Application.Releases.IReleaseFlagGate>(
            new OnlyReleaseFlagGate(FlowOS.BuildingBlocks.Application.Releases.ReleaseFlags.SpacesPremisesWizard));
        Services.AddSingleton<FlowOS.Web.Admin.IPremisesClient>(new PremisesWizardHostTests.FakePremisesClient());
        Services.AddSingleton(NSubstitute.Substitute.For<FlowOS.Web.Practitioner.IPremisesHallCreator>());
        Services.AddSingleton(NSubstitute.Substitute.For<FlowOS.Web.Practitioner.IPremisesSpaceCreator>());
        Services.AddScoped<FlowOS.Web.Practitioner.PremisesWizardSession>();
        Services.AddSingleton<FlowOS.Web.Leasing.IRentalTermsClient>(new PremisesWizardHostTests.FakeRentalTermsClient());
    }

    [Fact]
    public void PremisesWizardFlag_Off_ShowsTheFlatForm_AndNoWizard()
    {
        var cut = RenderPage(_tenantId);

        Assert.NotEmpty(cut.FindAll("input[name=hall-name]"));
        Assert.Empty(cut.FindAll(".wiz"));
    }

    [Fact]
    public void PremisesWizardFlag_On_ShowsTheTwoStepHallWizard_NotTheFlatForm()
    {
        WizardServices();

        var cut = RenderPage(_tenantId);

        Assert.NotEmpty(cut.FindAll(".wiz"));
        Assert.Equal(2, cut.FindAll(".wiz-seg").Count);
        Assert.NotEmpty(cut.FindAll("input[name=premises-hall-name]"));
        Assert.Empty(cut.FindAll("input[name=hall-name]"));
    }

    [Fact]
    public void PremisesWizardFlag_On_WithAReturnUrl_KeepsTheFlatForm()
    {
        WizardServices();
        Services.GetRequiredService<NavigationManager>().NavigateTo("/practitioner/venues/new?returnUrl=%2Fpractitioner%2Fevents%2Fnew");

        var cut = RenderPage(_tenantId);

        Assert.NotEmpty(cut.FindAll("input[name=hall-name]"));
        Assert.Empty(cut.FindAll(".wiz"));
    }

    [Fact]
    public void Renders_All_Hall_Fields()
    {
        var cut = RenderPage(_tenantId);

        Assert.NotEmpty(cut.FindAll("input[name=hall-name]"));
        Assert.NotEmpty(cut.FindAll("input[name=hall-capacity]"));
        Assert.NotEmpty(cut.FindAll("input[name=hall-equipment]"));
        Assert.NotEmpty(cut.FindAll("input[type=file]"));
    }

    [Fact]
    public void Save_Calls_CreateHall_With_Entered_Values()
    {
        var cut = RenderPage(_tenantId);

        cut.Find("input[name=hall-name]").Change("Main Hall");
        cut.Find("input[name=hall-capacity]").Change("24");
        cut.Find("input[name=hall-equipment]").Change("Mirrors, mats");
        PickAndConfirmPhoto(cut);
        cut.Find("form").Submit();

        cut.WaitForAssertion(() =>
        {
            Assert.True(_client.CreateCalled);
            Assert.Equal(_tenantId, _client.LastTenantId);
            Assert.Equal("Main Hall", _client.LastName);
            Assert.Equal(24, _client.LastCapacity);
            Assert.Equal("Mirrors, mats", _client.LastEquipment);
            Assert.Equal("/media/fake-photo", _client.LastPhotoUrl);
        });
    }

    private static void PickAndConfirmPhoto(IRenderedComponent<CascadingValue<Task<AuthenticationState>>> cut)
    {
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[type=file]")));
        cut.FindComponent<InputFile>().UploadFiles(
            InputFileContent.CreateFromText("the original picked bytes", "photo.jpg", contentType: "image/jpeg"));
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fsh-sheet")));
        cut.Find(".fu-crop-acts .fu-trigger").Click();
    }

    [Fact]
    public void Save_Passes_Null_For_Empty_Optional_Fields()
    {
        var cut = RenderPage(_tenantId);

        cut.Find("input[name=hall-name]").Change("Studio B");
        cut.Find("input[name=hall-capacity]").Change("10");
        cut.Find("form").Submit();

        cut.WaitForAssertion(() =>
        {
            Assert.True(_client.CreateCalled);
            Assert.Null(_client.LastEquipment);
            Assert.Null(_client.LastPhotoUrl);
        });
    }

    [Fact]
    public void Navigates_To_Venues_After_Successful_Create()
    {
        var cut = RenderPage(_tenantId);

        cut.Find("input[name=hall-name]").Change("Studio C");
        cut.Find("input[name=hall-capacity]").Change("12");
        cut.Find("form").Submit();

        var nav = Services.GetRequiredService<NavigationManager>();
        // #8849 / D52-C8 — it returns to the list naming the hall it made, so the list can highlight it.
        cut.WaitForAssertion(() =>
        {
            var landed = new Uri(nav.Uri);
            Assert.Equal("/practitioner/venues", landed.AbsolutePath);
            Assert.Contains("created=", landed.Query);
        });
    }

    [Fact]
    public void GeneralFailure_ShowsThePlate_KeepsTypedValues_AndRetrySubmitsAgain()
    {
        _client.FailNextCreate = true;
        var cut = RenderPage(_tenantId);

        cut.Find("input[name=hall-name]").Change("Studio C");
        cut.Find("input[name=hall-capacity]").Change("12");
        cut.Find("form").Submit();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(".fge")));
        Assert.Equal("Studio C", cut.Find("input[name=hall-name]").GetAttribute("value"));

        cut.Find(".fge-retry").Click();

        var nav = Services.GetRequiredService<NavigationManager>();
        // #8849 / D52-C8 — it returns to the list naming the hall it made, so the list can highlight it.
        cut.WaitForAssertion(() =>
        {
            var landed = new Uri(nav.Uri);
            Assert.Equal("/practitioner/venues", landed.AbsolutePath);
            Assert.Contains("created=", landed.Query);
        });
        Assert.Equal(2, _client.CreateCalls);
    }

    [Fact]
    public void Without_Tenant_Shows_Forbidden_And_Does_Not_Create()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "NoTenant"),
            new Claim(ClaimTypes.Role, FlowOSRoles.Host),
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        var cut = Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<CreateHallPage>());

        Assert.Empty(cut.FindAll("input[name=hall-name]"));
        Assert.False(_client.CreateCalled);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderPage(Guid tenantId)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Host"),
            new Claim(ClaimTypes.Role, FlowOSRoles.Host),
            new Claim("tenant_id", tenantId.ToString())
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<CreateHallPage>());
    }

    private sealed class FakeHostCalendarClient : IHostCalendarClient
    {
        public bool CreateCalled { get; private set; }
        public bool FailNextCreate { get; set; }
        public int CreateCalls { get; private set; }
        public Guid LastTenantId { get; private set; }
        public string LastName { get; private set; } = string.Empty;
        public int LastCapacity { get; private set; }
        public string? LastEquipment { get; private set; }
        public string? LastPhotoUrl { get; private set; }

        public Task<Guid> CreateHallAsync(Guid tenantId, string name, int capacity, string? equipment, string? photoUrl, CancellationToken cancellationToken)
        {
            CreateCalled = true;
            CreateCalls++;
            if (FailNextCreate)
            {
                FailNextCreate = false;
                throw new HttpRequestException("no connection");
            }

            LastTenantId = tenantId;
            LastName = name;
            LastCapacity = capacity;
            LastEquipment = equipment;
            LastPhotoUrl = photoUrl;
            return Task.FromResult(Guid.NewGuid());
        }

        public Task<HostCalendarDay> GetCalendarAsync(Guid tenantId, DateOnly date, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<IReadOnlyList<HallView>> GetHallsAsync(Guid tenantId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<HallView>>([]);
        public Task UpdateHallAsync(Guid tenantId, Guid hallId, string name, int capacity, string? equipment, string? photoUrl, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task DeleteHallAsync(Guid tenantId, Guid hallId, CancellationToken cancellationToken)
            => throw new NotSupportedException();
        public Task<string> UploadHallPhotoAsync(Guid tenantId, string contentType, Stream stream, CancellationToken cancellationToken)
            => Task.FromResult("/media/fake-photo");
    }
}
