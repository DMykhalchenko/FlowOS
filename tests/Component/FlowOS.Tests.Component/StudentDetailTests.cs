using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using FlowOS.Web.Relationships;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #2417 — StudentDetail replaces the fd-ns-* card's inline «Привітати» button: the action lives on
// the contextual nav-dock (ShellDockState), mirroring EventDetail's Dock.Enter/Exit pattern.
public sealed class StudentDetailTests : FlowOSTestContext
{
    [Fact]
    public void RendersName_AndDiscipline()
    {
        var cut = Render<StudentDetail>(p => p.Add(c => c.Student, MakeStudent(discipline: "Yoga")));

        Assert.Equal("Марія К.", cut.Find(".sd-hero-title").TextContent.Trim());
        Assert.Equal("Yoga", cut.Find(".sd-hero-ctx").TextContent.Trim());
    }

    [Fact]
    public void NotWelcomed_DockOffersGreet_AsAPrimaryKey()
    {
        // IconName ("check"/"back-arrow") is asserted rather than Label — the label text is localized
        // (resolves per-culture; "Привітати" only holds under uk-UA), the icon name is not.
        Render<StudentDetail>(p => p
            .Add(c => c.Student, MakeStudent())
            .Add(c => c.IsWelcomed, false));

        var dock = Services.GetRequiredService<ShellDockState>();
        Assert.NotNull(dock.Current);
        var keys = dock.Current!.Keys!;
        Assert.Contains(keys, k => k.IconName == "check" && k.Kind == DockKeyKind.Primary);
        Assert.Contains(keys, k => k.IconName == "back-arrow");
    }

    [Fact]
    public void AlreadyWelcomed_DockIsCloseOnly()
    {
        Render<StudentDetail>(p => p
            .Add(c => c.Student, MakeStudent())
            .Add(c => c.IsWelcomed, true));

        var dock = Services.GetRequiredService<ShellDockState>();
        var keys = dock.Current!.Keys!;
        Assert.DoesNotContain(keys, k => k.IconName == "check");
        Assert.Contains(keys, k => k.IconName == "back-arrow");
    }

    [Fact]
    public async Task GreetKey_InvokesOnGreet_ThenOnClose()
    {
        var greeted = false;
        var closed = false;
        var cut = Render<StudentDetail>(p => p
            .Add(c => c.Student, MakeStudent())
            .Add(c => c.IsWelcomed, false)
            .Add(c => c.OnGreet, () => greeted = true)
            .Add(c => c.OnClose, () => closed = true));

        var dock = Services.GetRequiredService<ShellDockState>();
        var greetKey = Assert.Single(dock.Current!.Keys!, k => k.IconName == "check");
        await cut.InvokeAsync(greetKey.OnClick.InvokeAsync);

        Assert.True(greeted);
        Assert.True(closed);
    }

    [Fact]
    public void Dispose_ExitsTheDock()
    {
        var cut = Render<StudentDetail>(p => p.Add(c => c.Student, MakeStudent()));
        var dock = Services.GetRequiredService<ShellDockState>();
        Assert.True(dock.ContextActive);

        cut.Instance.Dispose();

        Assert.False(dock.ContextActive);
    }

    // #4953 — «Прибрати» never shares "check"/"back-arrow" with the keys beside it (component-canon
    // §6b's destructive-key law); it is offered in BOTH welcome states, unlike Greet.
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void Sever_IsAlwaysOffered_AsADangerKey(bool isWelcomed)
    {
        Render<StudentDetail>(p => p
            .Add(c => c.Student, MakeStudent())
            .Add(c => c.IsWelcomed, isWelcomed));

        var dock = Services.GetRequiredService<ShellDockState>();
        Assert.Contains(dock.Current!.Keys!, k => k.IconName == "remove" && k.Kind == DockKeyKind.Danger);
    }

    [Fact]
    public async Task SeverKey_CallsClient_ThenInvokesOnSever_ThenOnClose()
    {
        var teacherId = new PlatformActorId(Guid.NewGuid());
        var student = MakeStudent();
        PlatformActorId? calledTeacher = null;
        PlatformActorId? calledStudent = null;
        Services.AddScoped<ITeacherStudentEdgeClient>(_ => new FakeTeacherStudentEdgeClient(
            onSever: (t, s) => { calledTeacher = t; calledStudent = s; }));

        var severed = false;
        var closed = false;
        var cut = Render<StudentDetail>(p => p
            .Add(c => c.Student, student)
            .Add(c => c.TeacherId, teacherId)
            .Add(c => c.OnSever, () => severed = true)
            .Add(c => c.OnClose, () => closed = true));

        var dock = Services.GetRequiredService<ShellDockState>();
        var severKey = Assert.Single(dock.Current!.Keys!, k => k.IconName == "remove");
        await cut.InvokeAsync(() => severKey.OnClick.InvokeAsync());

        Assert.Equal(teacherId, calledTeacher);
        Assert.Equal(student.StudentId, calledStudent!.Value.Value);
        Assert.True(severed);
        Assert.True(closed);
    }

    [Fact]
    public async Task SeverKey_OnFailure_ShowsNotice_AndDoesNotCloseOrInvokeOnSever()
    {
        Services.AddScoped<ITeacherStudentEdgeClient>(_ => new FakeTeacherStudentEdgeClient(
            severThrows: true));

        var severed = false;
        var closed = false;
        var cut = Render<StudentDetail>(p => p
            .Add(c => c.Student, MakeStudent())
            .Add(c => c.OnSever, () => severed = true)
            .Add(c => c.OnClose, () => closed = true));

        var dock = Services.GetRequiredService<ShellDockState>();
        var severKey = Assert.Single(dock.Current!.Keys!, k => k.IconName == "remove");
        await cut.InvokeAsync(() => severKey.OnClick.InvokeAsync());

        Assert.False(severed);
        Assert.False(closed);
        Assert.Contains("sd-notice", cut.Markup);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void RendersEdgeFactRows_InEveryGreetState(bool welcomed)
    {
        var cut = Render<StudentDetail>(p => p
            .Add(c => c.Student, MakeStudent())
            .Add(c => c.IsWelcomed, welcomed));

        Assert.Equal(2, cut.FindAll(".sd-row").Count);
    }

    [Fact]
    public void ChannelRow_DiffersBetweenOpenAndRevoked()
    {
        var open = Render<StudentDetail>(p => p.Add(c => c.Student, MakeStudent(channelOpen: true)));
        var openValue = open.FindAll(".sd-row-rt")[1].TextContent.Trim();

        var revoked = Render<StudentDetail>(p => p.Add(c => c.Student, MakeStudent(channelOpen: false)));
        var revokedValue = revoked.FindAll(".sd-row-rt")[1].TextContent.Trim();

        Assert.NotEmpty(openValue);
        Assert.NotEmpty(revokedValue);
        Assert.NotEqual(openValue, revokedValue);
    }

    private static NewStudentFeedItem MakeStudent(string? discipline = null, bool channelOpen = true) =>
        new(Guid.NewGuid(), "Марія К.", discipline, "wood", null, DateTimeOffset.UtcNow, channelOpen);

    private sealed class FakeTeacherStudentEdgeClient(
        Action<PlatformActorId, PlatformActorId>? onSever = null, bool severThrows = false)
        : ITeacherStudentEdgeClient
    {
        public Task EstablishAsync(PlatformActorId teacherId, PlatformActorId studentId, CancellationToken cancellationToken)
            => Task.CompletedTask;

        public Task SeverAsync(PlatformActorId teacherId, PlatformActorId studentId, CancellationToken cancellationToken)
        {
            if (severThrows)
                throw new InvalidOperationException("relationships.edge_not_found");

            onSever?.Invoke(teacherId, studentId);
            return Task.CompletedTask;
        }

        public Task<IReadOnlyList<PlatformActorId>> GetStudentsAsync(PlatformActorId teacherId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<PlatformActorId>>([]);

        public Task<IReadOnlyList<TeacherChannelRowDto>> GetOpenChannelTeachersAsync(PlatformActorId studentId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<TeacherChannelRowDto>>([]);

        public Task RevokeChannelAsync(PlatformActorId studentId, PlatformActorId teacherId, CancellationToken cancellationToken)
            => Task.CompletedTask;

        public Task<bool> HasOpenChannelAsync(PlatformActorId teacherId, PlatformActorId studentId, CancellationToken cancellationToken)
            => Task.FromResult(true);
    }
}
