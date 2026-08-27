using System.Security.Claims;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Web.Components.Shared.Settings;
using FlowOS.Web.Relationships;
using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tests.Component;

// #4577 — the teacher-facing surface over DEC-097's derived TeacherClientAct chain.
// GetClientRelationshipsForTeacherHandler and SetTeacherClientVisibilityHandler had no caller anywhere in
// src/Web/ before this; these tests pin the DoD's row content and the per-client (not coarser) toggle.
public sealed class ClientRelationshipsSettingsBodyTests : FlowOSTestContext
{
    private readonly FakeClientRelationshipsClient _client = new();

    public ClientRelationshipsSettingsBodyTests()
    {
        Services.AddSingleton<IClientRelationshipsClient>(_client);
    }

    [Fact]
    public void NoRelationships_RendersEmptyState()
    {
        var cut = RenderBody(Guid.NewGuid());

        cut.WaitForAssertion(() =>
        {
            var visible = string.Concat(cut.Nodes.Select(n => n.TextContent));
            Assert.Contains("No client relationships yet", visible);
        });
    }

    // DoD: display label, or "N contacts since <date>" when the teacher never set one.
    [Fact]
    public void LabelledClient_ShowsItsOwnLabel_NotTheFallback()
    {
        var teacher = Guid.NewGuid();
        _client.Relationships =
        [
            new ClientRelationshipSummary(
                new PlatformActorId(Guid.NewGuid()), "Оксана К.", Hidden: false,
                new DateTimeOffset(2025, 8, 12, 0, 0, 0, TimeSpan.Zero),
                new DateTimeOffset(2026, 8, 20, 0, 0, 0, TimeSpan.Zero), ActCount: 14),
        ];

        var cut = RenderBody(teacher);

        cut.WaitForAssertion(() =>
        {
            var visible = string.Concat(cut.Nodes.Select(n => n.TextContent));
            Assert.Contains("Оксана К.", visible);
            Assert.DoesNotContain("contacts since", visible);
        });
    }

    [Fact]
    public void UnlabelledClient_FallsBackToContactsSinceDate()
    {
        var teacher = Guid.NewGuid();
        _client.Relationships =
        [
            new ClientRelationshipSummary(
                new PlatformActorId(Guid.NewGuid()), DisplayLabel: null, Hidden: false,
                new DateTimeOffset(2026, 3, 2, 0, 0, 0, TimeSpan.Zero),
                new DateTimeOffset(2026, 8, 18, 0, 0, 0, TimeSpan.Zero), ActCount: 3),
        ];

        var cut = RenderBody(teacher);

        cut.WaitForAssertion(() =>
        {
            var visible = string.Concat(cut.Nodes.Select(n => n.TextContent));
            Assert.Contains("3 contacts since", visible);
        });
    }

    // DoD: relationship-started date, last-act date, act count are all rendered — regardless of whether
    // the title is a label or the fallback.
    [Fact]
    public void Row_ShowsStartDate_LastActDate_AndActCount()
    {
        var teacher = Guid.NewGuid();
        _client.Relationships =
        [
            new ClientRelationshipSummary(
                new PlatformActorId(Guid.NewGuid()), "Ігор П.", Hidden: false,
                new DateTimeOffset(2025, 1, 4, 0, 0, 0, TimeSpan.Zero),
                new DateTimeOffset(2026, 7, 30, 0, 0, 0, TimeSpan.Zero), ActCount: 41),
        ];

        var cut = RenderBody(teacher);

        cut.WaitForAssertion(() =>
        {
            var visible = string.Concat(cut.Nodes.Select(n => n.TextContent));
            Assert.Contains("4 Jan 2025", visible);
            Assert.Contains("30 Jul 2026", visible);
            Assert.Contains("41 acts", visible);
        });
    }

    // DEC-097 owner ruling Q4 — PER-CLIENT, not a coarser toggle: toggling one row must call the command
    // for exactly that client's actor id, and must not affect a second row.
    [Fact]
    public async Task TogglingOneRow_CallsSetVisibilityForThatClientOnly()
    {
        var teacher = Guid.NewGuid();
        var keptVisible = new PlatformActorId(Guid.NewGuid());
        var toHide = new PlatformActorId(Guid.NewGuid());
        _client.Relationships =
        [
            new ClientRelationshipSummary(keptVisible, "Keep", false, DateTimeOffset.UtcNow.AddDays(-30), DateTimeOffset.UtcNow, 1),
            new ClientRelationshipSummary(toHide, "Hide me", false, DateTimeOffset.UtcNow.AddDays(-30), DateTimeOffset.UtcNow, 1),
        ];

        var cut = RenderBody(teacher);
        cut.WaitForAssertion(() => Assert.Equal(2, cut.FindAll("input[type=checkbox]").Count));

        var checkboxes = cut.FindAll("input[type=checkbox]");
        await cut.InvokeAsync(() => checkboxes[1].Change(false));

        cut.WaitForAssertion(() =>
        {
            Assert.Single(_client.VisibilityCalls);
            Assert.Equal((new PlatformActorId(teacher), toHide, true), _client.VisibilityCalls[0]);
        });
    }

    [Fact]
    public void SetVisibilityFailure_ShowsErrorAndLeavesTheRowUnchanged()
    {
        var teacher = Guid.NewGuid();
        var client = new PlatformActorId(Guid.NewGuid());
        _client.Relationships = [new ClientRelationshipSummary(client, "Оксана К.", false, DateTimeOffset.UtcNow.AddDays(-30), DateTimeOffset.UtcNow, 1)];
        _client.FailWith = new InvalidOperationException("relationships.no_client_relationship");

        var cut = RenderBody(teacher);
        cut.WaitForAssertion(() => Assert.Single(cut.FindAll("input[type=checkbox]")));

        cut.Find("input[type=checkbox]").Change(false);

        cut.WaitForAssertion(() =>
        {
            var visible = string.Concat(cut.Nodes.Select(n => n.TextContent));
            Assert.Contains("relationships.no_client_relationship", visible);
            // The failed toggle did not flip the underlying model — re-rendering still shows it checked.
            Assert.True(cut.Find("input[type=checkbox]").HasAttribute("checked"));
        });
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderBody(Guid actorId)
    {
        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(ClaimTypes.Name, "Teacher"),
            new Claim("platform_actor_id", actorId.ToString())
        ], "test"));
        var authState = Task.FromResult(new AuthenticationState(user));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, authState)
            .AddChildContent<ClientRelationshipsSettingsBody>());
    }

    private sealed class FakeClientRelationshipsClient : IClientRelationshipsClient
    {
        public IReadOnlyList<ClientRelationshipSummary> Relationships { get; set; } = [];
        public List<(PlatformActorId Teacher, PlatformActorId Client, bool Hidden)> VisibilityCalls { get; } = [];
        public Exception? FailWith { get; set; }

        public Task<IReadOnlyList<ClientRelationshipSummary>> GetOwnRelationshipsAsync(
            PlatformActorId teacherId, CancellationToken cancellationToken)
            => Task.FromResult(Relationships);

        public Task SetVisibilityAsync(
            PlatformActorId teacherId, PlatformActorId clientActorId, bool hidden, CancellationToken cancellationToken)
        {
            if (FailWith is not null) throw FailWith;
            VisibilityCalls.Add((teacherId, clientActorId, hidden));
            return Task.CompletedTask;
        }
    }
}
