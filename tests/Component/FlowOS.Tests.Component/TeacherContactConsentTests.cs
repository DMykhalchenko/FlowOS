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
public sealed class TeacherContactConsentTests : FlowOSTestContext
{
    private readonly IStudentClient _student;
    private readonly IAccountContactClient _account;

    public TeacherContactConsentTests()
    {
        _student = Services.GetRequiredService<IStudentClient>();
        _account = Services.GetRequiredService<IAccountContactClient>();
        _student.SetTeacherContactDisclosureAsync(default, default, default, default)
            .ReturnsForAnyArgs(Task.FromResult(Profile("None")));
    }

    [Fact]
    public void PhoneChosen_FieldEmpty_AccountHasPhone_OffersTheAction_AndDisclosesNothing()
    {
        Arrange(profile: Profile("Phone"), account: new AccountContactDto("+380501234567", "a@b.test"));

        var cut = RenderConsent();

        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("[data-action='take-from-profile']")));
        _student.DidNotReceiveWithAnyArgs().SetTeacherContactDisclosureAsync(default, default, default, default);
    }

    [Fact]
    public void TakingFromProfile_FillsTheField_AndSavesThroughTheNormalCommit()
    {
        Arrange(profile: Profile("Phone"), account: new AccountContactDto("+380501234567", null));
        var cut = RenderConsent();
        cut.WaitForAssertion(() => cut.Find("[data-action='take-from-profile']"));

        cut.Find("[data-action='take-from-profile']").Click();

        cut.WaitForAssertion(() => Assert.Equal("+380501234567", cut.Find("input[name='TeacherContactPhone']").GetAttribute("value")));
        _student.Received(1).SetTeacherContactDisclosureAsync(
            Arg.Any<PlatformActorId>(), TeacherContactDisclosureKind.Phone, "+380501234567", Arg.Any<CancellationToken>());
        Assert.Empty(cut.FindAll("[data-action='take-from-profile']"));
    }

    [Fact]
    public void RefusedTake_LeavesTheFieldEmpty_AndShowsTheError()
    {
        Arrange(profile: Profile("Phone"), account: new AccountContactDto("+380501234567", null));
        _student.SetTeacherContactDisclosureAsync(default, default, default, default)
            .ReturnsForAnyArgs<Task<StudentProfileDto>>(_ => throw new InvalidOperationException("student.teacher_contact_phone_invalid"));
        var cut = RenderConsent();
        cut.WaitForAssertion(() => cut.Find("[data-action='take-from-profile']"));

        cut.Find("[data-action='take-from-profile']").Click();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".tcc-message--error")));
        Assert.True(string.IsNullOrEmpty(cut.Find("input[name='TeacherContactPhone']").GetAttribute("value")));
        Assert.NotEmpty(cut.FindAll("[data-action='take-from-profile']"));
    }

    [Fact]
    public void AccountReadThrows_ConsentStillRenders_WithoutTheAction()
    {
        _student.GetOwnProfileAsync(default, default).ReturnsForAnyArgs(Task.FromResult<StudentProfileDto?>(Profile("Phone")));
        _account.GetOwnAsync(default!, default).ReturnsForAnyArgs<Task<AccountContactDto>>(_ => throw new InvalidOperationException("boom"));

        var cut = RenderConsent();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[name='TeacherContactPhone']")));
        Assert.Empty(cut.FindAll("[data-action='take-from-profile']"));
    }

    [Fact]
    public void EmailSegment_TakesTheAccountEmail_NotThePhone()
    {
        Arrange(profile: Profile("Email"), account: new AccountContactDto("+380501234567", "me@flow.test"));
        var cut = RenderConsent();
        cut.WaitForAssertion(() => cut.Find("[data-action='take-from-profile']"));

        cut.Find("[data-action='take-from-profile']").Click();

        _student.Received(1).SetTeacherContactDisclosureAsync(
            Arg.Any<PlatformActorId>(), TeacherContactDisclosureKind.Email, "me@flow.test", Arg.Any<CancellationToken>());
    }

    [Fact]
    public void NoAccountValueForTheSegment_NoAction()
    {
        Arrange(profile: Profile("Phone"), account: new AccountContactDto(null, "me@flow.test"));

        var cut = RenderConsent();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[name='TeacherContactPhone']")));
        Assert.Empty(cut.FindAll("[data-action='take-from-profile']"));
    }

    [Fact]
    public void FieldAlreadyFilled_NoAction()
    {
        Arrange(profile: Profile("Phone", phone: "+380671112233"), account: new AccountContactDto("+380501234567", null));

        var cut = RenderConsent();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll("input[name='TeacherContactPhone']")));
        Assert.Empty(cut.FindAll("[data-action='take-from-profile']"));
    }

    [Fact]
    public void NothingChosen_AccountHasValues_NoActionAndNothingDisclosed()
    {
        Arrange(profile: Profile("None"), account: new AccountContactDto("+380501234567", "me@flow.test"));

        var cut = RenderConsent();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".tcc-consent")));
        Assert.Empty(cut.FindAll("[data-action='take-from-profile']"));
        _student.DidNotReceiveWithAnyArgs().SetTeacherContactDisclosureAsync(default, default, default, default);
    }

    private static StudentProfileDto Profile(string kind, string? phone = null) =>
        new(Guid.NewGuid(), Guid.NewGuid(), "Someone", "Active", [], false, "Kyiv", DateTimeOffset.UtcNow,
            kind, phone, null);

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
