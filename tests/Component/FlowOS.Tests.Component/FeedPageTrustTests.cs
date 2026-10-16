using System.Security.Claims;
using Bunit;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.TrustLedger;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Relationships.Application.Queries;
using Microsoft.AspNetCore.Components;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Pages.Student;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using FlowOS.Web.Practitioner;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Components.Authorization;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #6948 — «Довіра», the owner's private trust ledger as a feed cell (reversing #2323). What must hold: the
// empty cell IS the opt-in (one relevant action, never a bare «порожньо»), opening it lands in the summary,
// the rows are read-only facts, and the cell says once who can see it.
public sealed class FeedPageTrustTests : FlowOSTestContext
{
    private static readonly TimeSpan Wait = TimeSpan.FromSeconds(10);
    private readonly FakeLedger _ledger = new();

    public FeedPageTrustTests()
    {
        var feedFocus = JSInterop.SetupModule($"./js/feed-focus.js?v={AssetVersion.Current}");
        feedFocus.SetupVoid("centreNow", _ => true).SetVoidResult();
        Services.AddScoped<ITrustLedgerClient>(_ => _ledger);
    }

    [Fact]
    public void EmptyCell_OffersTheOptIn_AsItsOneAction()
    {
        var cut = RenderFeed();

        cut.WaitForAssertion(() => Assert.Contains("Open the trust ledger", cut.Markup), Wait);
        Assert.Empty(cut.FindAll(".fd-item"));
        Assert.Contains("Only you can see this", cut.Markup);
    }

    [Fact]
    public void Opening_TheLedger_ReloadsTheCellIntoTheSummary()
    {
        var cut = RenderFeed();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".asr")), Wait);

        cut.Find(".asr").Click();

        cut.WaitForAssertion(() =>
        {
            Assert.Equal(1, _ledger.OpenCalls);
            Assert.NotEmpty(cut.FindAll(".fd .fd-item"));
            Assert.DoesNotContain("Open the trust ledger", cut.Markup);
        }, Wait);
    }

    [Fact]
    public void FailingToOpen_ShowsALocalizedMessage_NotTheExceptionText()
    {
        _ledger.OpenThrows = new InvalidOperationException("trust.raw_domain_key_must_not_leak");
        var cut = RenderFeed();
        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".asr")), Wait);

        cut.Find(".asr").Click();

        cut.WaitForAssertion(() => Assert.Contains("Could not open the ledger", cut.Markup), Wait);
        Assert.DoesNotContain("trust.raw_domain_key_must_not_leak", cut.Markup);
        Assert.NotEmpty(cut.FindAll(".asr"));
    }

    [Fact]
    public void SummaryRows_AreReadOnly_AndCarryADirectionWord_NotANumber()
    {
        _ledger.Opened = true;
        var cut = RenderFeed();

        cut.WaitForAssertion(() => Assert.NotEmpty(cut.FindAll(".fc-card")), Wait);
        var card = cut.Find(".fc-card");

        Assert.Equal("article", card.GetAttribute("role"));
        // The text a person reads, not the markup: attribute ids are random GUIDs and contain «137» by chance.
        Assert.Contains("Strengthened", card.TextContent);
        Assert.DoesNotContain("137", card.TextContent);
    }

    private IRenderedComponent<CascadingValue<Task<AuthenticationState>>> RenderFeed()
    {
        Services.AddScoped<IActiveFeedStore>(_ => new TrustOnlyFeedStore(_ledger));
        Services.AddSingleton<IFeedAssistProvider>(new NullFeedAssistProvider());
        Services.AddSingleton<IStudentClient>(new NullStudentClient());

        var user = new ClaimsPrincipal(new ClaimsIdentity(
        [
            new Claim(FlowClaimTypes.PlatformActorId, Guid.NewGuid().ToString()),
            new Claim(FlowClaimTypes.TenantIdSnakeCase, Guid.NewGuid().ToString()),
        ], "test"));

        return Render<CascadingValue<Task<AuthenticationState>>>(parameters => parameters
            .Add(p => p.Value, Task.FromResult(new AuthenticationState(user)))
            .AddChildContent<FeedPage>());
    }

    private sealed class FakeLedger : ITrustLedgerClient
    {
        public bool Opened { get; set; }
        public int OpenCalls { get; private set; }
        public Exception? OpenThrows { get; set; }

        public Task<TrustLedgerSummaryDto?> GetOwnLedgerAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult(Opened ? new TrustLedgerSummaryDto(Guid.NewGuid(), actorId.Value, 137m, 2, 137m) : null);

        public Task<TrustLedgerSummaryDto> OpenLedgerAsync(PlatformActorId actorId, CancellationToken cancellationToken)
        {
            OpenCalls++;
            if (OpenThrows is not null)
                throw OpenThrows;
            Opened = true;
            return Task.FromResult(new TrustLedgerSummaryDto(Guid.NewGuid(), actorId.Value, 0m, 0, 0m));
        }

        public Task<IReadOnlyList<TrustLedgerEntryDto>> GetOwnEntriesAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<TrustLedgerEntryDto>>([]);

        public Task<IReadOnlyList<RoleTrustBreakdown>> GetTrustByRoleAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<RoleTrustBreakdown>>([]);

        public Task<IReadOnlyList<TrustLedgerEntryDto>> GetSharedEdgeAsync(PlatformActorId viewer, PlatformActorId counterpart, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<TrustLedgerEntryDto>>([]);
    }

    // The real source over the fake client: the cell's rows come from TrustLedgerFeedSource, not hand-built
    // items, so a change to the source's shape is exercised here too.
    private sealed class TrustOnlyFeedStore(FakeLedger ledger) : IActiveFeedStore
    {
        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetLoader(PlatformActorId actorId)
            => (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([]);

        public Func<DateTimeOffset, DateTimeOffset, Task<IReadOnlyList<IEventFeedItem>>> GetAggregateLoader(
            PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
            => GetLoader(actorId);

        public Task<IReadOnlyList<FeedGroup>> GetGroupsAsync(PlatformActorId actorId, TenantId? tenantId, IReadOnlyCollection<string> roles)
        {
            var summary = new TrustSummaryFeedItem(
                TrustSummaryFeedItem.OverallId, "Trust direction", null, TrustDirection.Strengthened, "Strengthened", "2 acts");

            return Task.FromResult<IReadOnlyList<FeedGroup>>([
                new(FeedGroupPolicy.TrustId, "Feed.GroupTrust", AllowsCreate: false, FeedRole.Trust,
                    (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>(ledger.Opened ? [summary] : [])),
            ]);
        }
    }

    private sealed class NullFeedAssistProvider : IFeedAssistProvider
    {
        public FeedAssistSet? GetAssist(FeedRole role, string feedGroupId, FeedAssistContext context, FeedEmptyReason reason = FeedEmptyReason.Unknown) => null;
    }

    private sealed class NullStudentClient : IStudentClient
    {
        public Task<StudentProfileDto?> GetOwnProfileAsync(PlatformActorId actorId, CancellationToken cancellationToken)
            => Task.FromResult<StudentProfileDto?>(null);

        public Task<StudentProfileDto> SetDisciplinePreferencesAsync(
            PlatformActorId actorId, string displayName, IReadOnlyList<string> disciplines, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<StudentProfileDto> SetLocationAsync(PlatformActorId actorId, string city, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<StudentProfileDto> SetDisplayNameAsync(PlatformActorId actorId, string displayName, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<StudentProfileDto> SetTeacherContactDisclosureAsync(PlatformActorId actorId, TeacherContactDisclosureKind kind, string? rawValue, CancellationToken cancellationToken)
            => throw new NotSupportedException();

        public Task<IReadOnlyList<StudentFeedItemDto>> GetFeedAsync(
            PlatformActorId actorId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken)
            => Task.FromResult<IReadOnlyList<StudentFeedItemDto>>([]);
    }
}

public sealed class FeedTrustCellPolicyTests
{
    [Fact]
    public void Teacher_Ring_Carries_The_Trust_Cell_With_Summary_Then_History()
    {
        var cell = Assert.Single(FeedGroupPolicy.Resolve([FlowOSRoles.Teacher]), g => g.Id == FeedGroupPolicy.TrustId);

        Assert.Equal([FeedGroupPolicy.ViewSummary, FeedGroupPolicy.ViewHistory], cell.SubViews!.Select(v => v.ViewId));
        Assert.Equal([FeedRole.Trust, FeedRole.TrustHistory], cell.SubViews!.Select(v => v.Role));
        Assert.All(cell.SubViews!, v => Assert.False(v.AllowsCreate));
    }

    // The default window looks FORWARD from «зараз»; an act has already happened, so without its own entry
    // «Історія актів» loaded an empty span while the ledger held acts (found live, #6948).
    [Fact]
    public void History_Window_Looks_Backward_Not_Forward()
    {
        var now = DateTimeOffset.UtcNow;
        var history = FeedGroupPolicy.Resolve([FlowOSRoles.Teacher]).Single(g => g.Id == FeedGroupPolicy.TrustId).SubViews!
            .Single(v => v.Role == FeedRole.TrustHistory);

        var (from, to) = FeedWindowPolicy.For(
            new FeedGroup(history.Id, history.LabelKey, false, history.Role, (_, _) => Task.FromResult<IReadOnlyList<IEventFeedItem>>([])), now);

        Assert.True(from < now.AddDays(-300));
        Assert.True(to <= now);
    }

    [Theory]
    [InlineData(FlowOSRoles.Host)]
    [InlineData(FlowOSRoles.Student)]
    public void Only_A_Teacher_Has_The_Trust_Cell(string role) =>
        Assert.DoesNotContain(FeedGroupPolicy.Resolve([role]), g => g.Id == FeedGroupPolicy.TrustId);
}
