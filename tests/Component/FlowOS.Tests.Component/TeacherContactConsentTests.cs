using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Components.Shared.Settings;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;

namespace FlowOS.Tests.Component;

// #7118 / DEC-169 — «Взяти з профілю». The account's phone or e-mail may FILL the disclosure field, but only when the
// student acts: rendering discloses nothing, and a value is saved only through the same commit as typing.
// #7152 / DEC-170 — both channels are always shown and independent; a filled field offers «Видалити».
public sealed class TeacherContactConsentTests : FlowOSTestContext
{
    private readonly IStudentClient _student;
    private readonly IAccountContactClient _account;

    public TeacherContactConsentTests()
    {
        _student = Services.GetRequiredService<IStudentClient>();
        _account = Services.GetRequiredService<IAccountContactClient>();
        _student.SetTeacherContactDisclosureAsync(default, default, default, default)
            .ReturnsForAnyArgs(Task.FromResult(Profile()));
    }

    private const string PhoneInput = "input[name='TeacherContactPhone']";
    private const string EmailInput = "input[name='TeacherContactEmail']";

    [Fact]
    public void BothFieldsAreAlwaysShown_NoSegmentedControl()
    {
        Arrange(profile: Profile(), account: new AccountContactDto(null, null));

        var cut = RenderConsent();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll(PhoneInput)));
        Assert.Single(cut.FindAll(EmailInput));
        Assert.Empty(cut.FindAll("[role='radiogroup'], .seg"));
        Assert.Empty(cut.FindAll(".tcc-consent-hint"));
    }

    [Fact]
    public void EmptyFields_AccountHasBoth_EachOffersTheAction_AndDisclosesNothing()
    {
        Arrange(profile: Profile(), account: new AccountContactDto("+380501234567", "a@b.test"));

        var cut = RenderConsent();

        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("[data-action='take-from-profile']").Count));
        _student.DidNotReceiveWithAnyArgs().SetTeacherContactDisclosureAsync(default, default, default, default);
    }

    [Fact]
    public void TakingFromProfile_FillsThePhone_AndSavesThroughTheNormalCommit_LeavingTheEmailAlone()
    {
        Arrange(profile: Profile(), account: new AccountContactDto("+380501234567", "a@b.test"));
        var cut = RenderConsent();
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("[data-action='take-from-profile']").Count));

        cut.FindAll("[data-action='take-from-profile']")[0].Click();

        cut.WaitForAssertion(() => Assert.Equal("+380501234567", cut.Find(PhoneInput).GetAttribute("value")));
        _student.Received(1).SetTeacherContactDisclosureAsync(
            Arg.Any<PlatformActorId>(), TeacherContactDisclosureKind.Phone, "+380501234567", Arg.Any<CancellationToken>());
        Assert.Single(cut.FindAll("[data-action='take-from-profile']"));
        Assert.True(string.IsNullOrEmpty(cut.Find(EmailInput).GetAttribute("value")));
    }

    [Fact]
    public void TakingTheEmail_SavesTheEmailChannel_NotThePhone()
    {
        Arrange(profile: Profile(), account: new AccountContactDto(null, "me@flow.test"));
        var cut = RenderConsent();
        cut.WaitForAssertion(() => cut.Find("[data-action='take-from-profile']"));

        cut.Find("[data-action='take-from-profile']").Click();

        _student.Received(1).SetTeacherContactDisclosureAsync(
            Arg.Any<PlatformActorId>(), TeacherContactDisclosureKind.Email, "me@flow.test", Arg.Any<CancellationToken>());
    }

    [Fact]
    public void FilledField_ShowsRemove_InsteadOfTake_AndRemoveClearsOnlyThatChannel()
    {
        Arrange(profile: Profile(phone: "+380671112233", email: "kept@flow.test"), account: new AccountContactDto("+380501234567", "a@b.test"));
        var cut = RenderConsent();
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("[data-action='remove-contact']").Count));
        Assert.Empty(cut.FindAll("[data-action='take-from-profile']"));

        cut.FindAll("[data-action='remove-contact']")[0].Click();

        _student.Received(1).SetTeacherContactDisclosureAsync(
            Arg.Any<PlatformActorId>(), TeacherContactDisclosureKind.Phone, null, Arg.Any<CancellationToken>());
        _student.DidNotReceive().SetTeacherContactDisclosureAsync(
            Arg.Any<PlatformActorId>(), TeacherContactDisclosureKind.Email, Arg.Any<string?>(), Arg.Any<CancellationToken>());
        cut.WaitForAssertion(() => Assert.True(string.IsNullOrEmpty(cut.Find(PhoneInput).GetAttribute("value"))));
        Assert.Equal("kept@flow.test", cut.Find(EmailInput).GetAttribute("value"));
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-action='take-from-profile']")));
    }

    [Fact]
    public void RefusedTake_LeavesTheFieldEmpty_AndShowsTheError()
    {
        Arrange(profile: Profile(), account: new AccountContactDto("+380501234567", null));
        _student.SetTeacherContactDisclosureAsync(default, default, default, default)
            .ReturnsForAnyArgs<Task<StudentProfileDto>>(_ => throw new InvalidOperationException("student.teacher_contact_phone_invalid"));
        var cut = RenderConsent();
        cut.WaitForAssertion(() => cut.Find("[data-action='take-from-profile']"));

        cut.Find("[data-action='take-from-profile']").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".tcc-message--error")));
        Assert.True(string.IsNullOrEmpty(cut.Find(PhoneInput).GetAttribute("value")));
        Assert.NotEmpty(cut.FindAll("[data-action='take-from-profile']"));
    }

    [Fact]
    public void RefusedRemove_KeepsTheStoredValueOnScreen()
    {
        Arrange(profile: Profile(phone: "+380671112233"), account: new AccountContactDto(null, null));
        _student.SetTeacherContactDisclosureAsync(default, default, default, default)
            .ReturnsForAnyArgs<Task<StudentProfileDto>>(_ => throw new InvalidOperationException("student.teacher_contact_phone_invalid"));
        var cut = RenderConsent();
        cut.WaitForAssertion(() => cut.Find("[data-action='remove-contact']"));

        cut.Find("[data-action='remove-contact']").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".tcc-message--error")));
        Assert.Equal("+380671112233", cut.Find(PhoneInput).GetAttribute("value"));
        Assert.NotEmpty(cut.FindAll("[data-action='remove-contact']"));
    }

    [Fact]
    public void AccountReadThrows_ConsentStillRenders_WithoutTheAction()
    {
        _student.GetOwnProfileAsync(default, default).ReturnsForAnyArgs(Task.FromResult<StudentProfileDto?>(Profile()));
        _account.GetOwnAsync(default!, default).ReturnsForAnyArgs<Task<AccountContactDto>>(_ => throw new InvalidOperationException("boom"));

        var cut = RenderConsent();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(PhoneInput)));
        Assert.Empty(cut.FindAll("[data-action='take-from-profile']"));
    }

    [Fact]
    public void NoAccountValue_AndEmptyField_NoAction()
    {
        Arrange(profile: Profile(), account: new AccountContactDto(null, null));

        var cut = RenderConsent();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(PhoneInput)));
        Assert.Empty(cut.FindAll("[data-action='take-from-profile'], [data-action='remove-contact']"));
    }

    private static StudentProfileDto Profile(string? phone = null, string? email = null) =>
        new(Guid.NewGuid(), Guid.NewGuid(), "Someone", "Active", [], false, "Kyiv", DateTimeOffset.UtcNow,
            (phone, email) switch
            {
                (not null, not null) => "Both",
                (not null, null) => "Phone",
                (null, not null) => "Email",
                _ => "None",
            }, phone, email);

    private void Arrange(StudentProfileDto profile, AccountContactDto account)
    {
        _student.GetOwnProfileAsync(default, default).ReturnsForAnyArgs(Task.FromResult<StudentProfileDto?>(profile));
        _account.GetOwnAsync(default!, default).ReturnsForAnyArgs(Task.FromResult(account));
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderConsent()
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Student"),
            new Claim("platform_actor_id", Guid.NewGuid().ToString()),
        ], "test"));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<TeacherContactConsent>());
    }
}
