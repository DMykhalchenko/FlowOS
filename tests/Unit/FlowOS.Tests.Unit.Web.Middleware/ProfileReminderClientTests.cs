// SPDX-License-Identifier: Apache-2.0
using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Web.Admin;
using FlowOS.Web.Components;
using FlowOS.Web.Notifications;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Profile;
using FlowOS.Web.SEO;
using FlowOS.Web.Security;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using NSubstitute.ExceptionExtensions;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Middleware;

// D52-P11 (#10630) — «Профіль · N з M · Заповнити» in «Потребує дії»: one row per role the person holds whose profile is not complete, until hidden for good.
public sealed class ProfileReminderClientTests
{
    private static readonly PlatformActorId Actor = new(Guid.Parse("11111111-2222-4333-8444-555555555555"));
    private static readonly TenantId Tenant = new(Guid.Parse("66666666-7777-4888-8999-aaaaaaaaaaaa"));

    private readonly IClientPermissionCheck _permissions = Substitute.For<IClientPermissionCheck>();
    private readonly IStudentProfileChecklistClient _students = Substitute.For<IStudentProfileChecklistClient>();
    private readonly ITeacherVisibilityClient _teachers = Substitute.For<ITeacherVisibilityClient>();
    private readonly IStudioSettingsClient _studios = Substitute.For<IStudioSettingsClient>();
    private readonly IHiddenBannerClient _hidden = Substitute.For<IHiddenBannerClient>();

    public ProfileReminderClientTests()
    {
        _hidden.GetAsync(Actor, Arg.Any<CancellationToken>()).Returns([]);
        StudentIs(open: 2);
    }

    private ProfileReminderClient Client => new(new ActiveFacetRoles(_permissions), _students, _teachers, _studios, _hidden, NullLogger<ProfileReminderClient>.Instance);

    private static ClaimsPrincipal User(bool withTenant = true) =>
        new(new ClaimsIdentity(withTenant ? [new Claim(FlowClaimTypes.PlatformActorId, Actor.Value.ToString()), new Claim(FlowClaimTypes.TenantIdSnakeCase, Tenant.Value.ToString())]
                                          : [new Claim(FlowClaimTypes.PlatformActorId, Actor.Value.ToString())], "test"));

    private void StudentIs(int open) =>
        _students.GetAsync(Arg.Any<ClaimsPrincipal>(), Actor, Arg.Any<CancellationToken>()).Returns(StudentProfileChecklist.For(new StudentProfileFacts(
            HasPhoto: open < 1, DisplayName: open < 2 ? "Олена Коваль" : null, Phone: open < 3 ? "+380501234567" : null, Email: open < 4 ? "o@example.com" : null,
            Interests: open < 5 ? 1 : 0, FollowsAnyone: false)));

    private void Holds(string policy) => _permissions.IsAuthorizedAsync(Arg.Any<ClaimsPrincipal>(), policy).Returns(true);

    private static IReadOnlyList<VisibilityItemState> Items(int total, int done) =>
        [.. Enum.GetValues<VisibilityItem>().Take(total).Select((item, i) => new VisibilityItemState(item, i < done))];

    private void TeacherIs(int done) =>
        _teachers.GetAsync(Actor, Arg.Any<CancellationToken>()).Returns(new TeacherVisibility(new TeacherVisibilityChecklist(Items(6, done)), null));

    private void SpaceIs(int done) =>
        _studios.GetVisibilityChecklistAsync(Tenant, Arg.Any<CancellationToken>()).Returns(new SpaceVisibilityChecklist(Items(8, done)));

    [Fact]
    public async Task AStudentWithAnIncompleteProfile_HasOneRow_KeptAgainstThemself()
    {
        var reminder = Assert.Single(await Client.GetAsync(User(), Actor, CancellationToken.None));

        Assert.Equal(ProfileReminderRole.Student, reminder.Role);
        Assert.Equal((3, 5), (reminder.Done, reminder.Total));
        Assert.Equal(Actor.Value, reminder.Subject);
        Assert.Equal(HiddenBannerKind.ProfileReminderStudent, reminder.HiddenKind);
        Assert.Equal("/settings?place=learn&open=profile&from=actual", reminder.Href);
    }

    [Fact]
    public async Task ACompleteStudentProfile_HasNoRow_TheOptionalFavouritesDoNotKeepIt()
    {
        StudentIs(open: 0);

        Assert.Empty(await Client.GetAsync(User(), Actor, CancellationToken.None));
    }

    [Fact]
    public async Task ATeacherAndASpaceOwner_GetARowForEachIncompleteRole()
    {
        Holds(AuthorizationPolicies.Practitioner);
        Holds(AuthorizationPolicies.StudioStaff);
        TeacherIs(done: 4);
        SpaceIs(done: 3);

        var reminders = await Client.GetAsync(User(), Actor, CancellationToken.None);

        Assert.Equal([ProfileReminderRole.Student, ProfileReminderRole.Teacher, ProfileReminderRole.Space], reminders.Select(r => r.Role));
        var teacher = reminders[1];
        Assert.Equal((4, 6, Actor.Value), (teacher.Done, teacher.Total, teacher.Subject));
        Assert.Equal("/settings?place=teach&open=visibility&from=actual", teacher.Href);
        var space = reminders[2];
        Assert.Equal((3, 8, Tenant.Value), (space.Done, space.Total, space.Subject));
        Assert.Equal("/settings?place=space&active=space-profile&open=visibility&from=actual", space.Href);
    }

    // The same test the role cards of «Меню» and /settings?place=teach use (#12009): a practitioner profile without the role gets no row whose sheet cannot open.
    [Fact]
    public async Task ATeacherChecklist_WithoutTheTeacherRole_IsNotARow()
    {
        TeacherIs(done: 1);

        Assert.DoesNotContain(await Client.GetAsync(User(), Actor, CancellationToken.None), r => r.Role == ProfileReminderRole.Teacher);
    }

    [Fact]
    public async Task ASpaceRow_NeedsTheSpaceInTheSession()
    {
        Holds(AuthorizationPolicies.StudioStaff);
        SpaceIs(done: 3);

        Assert.DoesNotContain(await Client.GetAsync(User(withTenant: false), Actor, CancellationToken.None), r => r.Role == ProfileReminderRole.Space);
    }

    [Fact]
    public async Task AHiddenReminder_IsNotARow_TheOtherRolesStay()
    {
        Holds(AuthorizationPolicies.Practitioner);
        Holds(AuthorizationPolicies.StudioStaff);
        TeacherIs(done: 4);
        SpaceIs(done: 3);
        _hidden.GetAsync(Actor, Arg.Any<CancellationToken>()).Returns([
            new HiddenBannerDto(HiddenBannerKind.ProfileReminderStudent, Actor.Value, null),
            new HiddenBannerDto(HiddenBannerKind.ProfileReminderSpace, Tenant.Value, null),
        ]);

        var reminder = Assert.Single(await Client.GetAsync(User(), Actor, CancellationToken.None));

        Assert.Equal(ProfileReminderRole.Teacher, reminder.Role);
    }

    // A space reminder is kept against the space: hiding it for another space does not hide this one.
    [Fact]
    public async Task ASpaceReminderHiddenForAnotherSpace_StillShows()
    {
        Holds(AuthorizationPolicies.StudioStaff);
        SpaceIs(done: 3);
        _hidden.GetAsync(Actor, Arg.Any<CancellationToken>()).Returns([new HiddenBannerDto(HiddenBannerKind.ProfileReminderSpace, Guid.NewGuid(), null)]);

        Assert.Contains(await Client.GetAsync(User(), Actor, CancellationToken.None), r => r.Role == ProfileReminderRole.Space);
    }

    [Fact]
    public async Task AFailedRead_IsNoRow_NeverAnError()
    {
        _hidden.GetAsync(Actor, Arg.Any<CancellationToken>()).ThrowsAsync(new InvalidOperationException("db down"));

        Assert.Empty(await Client.GetAsync(User(), Actor, CancellationToken.None));
    }

    [Theory]
    [InlineData(ProfileReminderRole.Student, HiddenBannerKind.ProfileReminderStudent)]
    [InlineData(ProfileReminderRole.Teacher, HiddenBannerKind.ProfileReminderTeacher)]
    [InlineData(ProfileReminderRole.Space, HiddenBannerKind.ProfileReminderSpace)]
    public async Task Hide_KeepsTheRolesKindAgainstItsSubject(ProfileReminderRole role, HiddenBannerKind kind)
    {
        var subject = role == ProfileReminderRole.Space ? Tenant.Value : Actor.Value;

        await Client.HideAsync(Actor, new ProfileReminder(role, 0, 0, subject), CancellationToken.None);

        await _hidden.Received(1).HideAsync(Actor, kind, subject, null, Arg.Any<CancellationToken>());
    }
}
