using Bunit;
using Microsoft.Extensions.Localization;
using FlowOS.Web.Localization;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Payments.Application.Queries;
using FlowOS.Web.Components;
using FlowOS.Web.Components.Shared;
using FlowOS.Web.Feed;
using FlowOS.Web.Memberships;
using FlowOS.Web.Payments;
using FlowOS.Web.Practitioner;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Component;

// #12666 (owner 11.12, «без ордера, варіант c»; boards TeacherPaymentsSale, TeacherSaleDetail): a teacher's own abonement sale waits for the money in their «Оплати»,
// as a row that asks «Прийняти», and its panel accepts it (cash or terminal) or withdraws it.
public sealed class TeacherSaleTests : FlowOSTestContext
{
    private static readonly PlatformActorId Teacher = new(Guid.NewGuid());
    private static readonly DateTimeOffset SoldAt = new(2026, 10, 29, 9, 52, 0, TimeSpan.Zero);

    private static TeacherSaleRow Row(string student = "Марія Бондар") => new(
        new TeacherMembershipSaleDto(Guid.NewGuid(), Guid.NewGuid(), "Базовий", 4, false, 30, 80000, new DateOnly(2026, 11, 18),
            TeacherMembershipSaleStatus.AwaitingPayment, null, SoldAt, null),
        student);

    private IRenderedComponent<TeacherSaleDetail> RenderDetail(FakeSales sales, TeacherSaleRow row, Action? onResolved = null)
    {
        Services.AddScoped<ITeacherMembershipSalesClient>(_ => sales);
        return Render<TeacherSaleDetail>(p => p
            .Add(c => c.Sale, new TeacherSaleFeedItem(row))
            .Add(c => c.TeacherId, Teacher)
            .Add(c => c.OnResolved, () => onResolved?.Invoke()));
    }

    private ShellDockState Dock => Services.GetRequiredService<ShellDockState>();

    private void Press(IRenderedComponent<TeacherSaleDetail> cut, string icon) =>
        cut.InvokeAsync(() => Dock.Current!.Keys!.Single(k => k.IconName == icon).OnClick.InvokeAsync());

    [Fact]
    public void TheRow_IsTheStudentAndThePrice_AndAsksToAccept()
    {
        var facts = ((IEventFeedItem)new TeacherSaleFeedItem(Row())).ListRow!;

        Assert.Equal("Марія Бондар", facts.Name);
        Assert.Equal(FeedRowAction.Accept, facts.Action);
        Assert.Contains("800", facts.Amount);
    }

    [Fact]
    public void ThePanel_ShowsWhatWasSold_AndOffersOnlyCashOrTerminal_WithAcceptOffUntilOneIsChosen()
    {
        var cut = RenderDetail(new FakeSales(), Row());

        Assert.Equal("Марія Бондар", cut.Find(".tsd-name").TextContent);
        Assert.StartsWith("Базовий · 4", cut.Find("[data-testid=teacher-sale-plan]").TextContent);
        Assert.Equal(2, cut.FindAll("[data-testid=teacher-sale-method]").Count);
        Assert.Contains(Dock.Current!.Keys!, k => k.IconName == "check" && k.Kind == DockKeyKind.Primary && !k.Enabled);
        Assert.Contains(Dock.Current!.Keys!, k => k.IconName == "cancel" && k.Kind == DockKeyKind.Destructive && k.Enabled);
    }

    [Fact]
    public void Accept_WithTheTerminal_AcceptsThatSale_AndTheRowLeaves()
    {
        var sales = new FakeSales();
        var row = Row();
        var resolved = false;
        var cut = RenderDetail(sales, row, () => resolved = true);

        cut.FindAll("[data-testid=teacher-sale-method]")[1].Click();
        Press(cut, "check");

        cut.WaitForAssertion(() => Assert.True(resolved));
        Assert.Equal((Teacher, row.Sale.Id, TeacherSalePaymentMethod.Terminal), Assert.Single(sales.Accepted));
        Assert.Empty(sales.Cancelled);
    }

    [Fact]
    public void CancelTheSale_WithdrawsIt_AndTheRowLeaves()
    {
        var sales = new FakeSales();
        var row = Row();
        var resolved = false;
        var cut = RenderDetail(sales, row, () => resolved = true);

        Press(cut, "cancel");

        cut.WaitForAssertion(() => Assert.True(resolved));
        Assert.Equal(row.Sale.Id, Assert.Single(sales.Cancelled));
        Assert.Empty(sales.Accepted);
    }

    [Fact]
    public void ARefusedAccept_StaysWithTheFailure_AndTheRowStays()
    {
        var sales = new FakeSales { Refusal = "membership.sale_not_found" };
        var resolved = false;
        var cut = RenderDetail(sales, Row(), () => resolved = true);

        cut.FindAll("[data-testid=teacher-sale-method]")[0].Click();
        Press(cut, "check");

        cut.WaitForAssertion(() => cut.Find("[data-testid=teacher-sale-error]"));
        Assert.False(resolved);
    }

    // Board TeacherPaymentsSale: the sale joins the teacher's «Оплати» only with Release.Memberships.TeacherSales; off, the sales are not even read.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheFeedSource_AddsTheAwaitingSales_OnlyWithTheFlag(bool flagOn)
    {
        var sales = new FakeSales { Awaiting = [Row()] };
        var gate = new OnlyReleaseFlagGate(flagOn ? [ReleaseFlags.MembershipsTeacherSales] : []);
        var source = new TeacherPaymentsFeedSource(new NoPayments(), sales, gate, NSubstitute.Substitute.For<ITeacherGiftSalesClient>(),
            Services.GetRequiredService<IStringLocalizer<PublicResource>>());

        var items = await source.GetAsync(Teacher.Value, SoldAt.AddDays(-7), SoldAt.AddDays(7), CancellationToken.None);

        Assert.Equal(flagOn ? 1 : 0, items.OfType<TeacherSaleFeedItem>().Count());
        Assert.Equal(flagOn ? 1 : 0, sales.Reads);
    }

    private sealed class FakeSales : ITeacherMembershipSalesClient
    {
        public List<(PlatformActorId Teacher, Guid Sale, TeacherSalePaymentMethod Method)> Accepted { get; } = [];

        public List<Guid> Cancelled { get; } = [];

        public IReadOnlyList<TeacherSaleRow> Awaiting { get; init; } = [];

        public string? Refusal { get; init; }

        public int Reads { get; private set; }

        public Task<IReadOnlyList<TeacherSaleRow>> GetAwaitingAsync(PlatformActorId teacherId, CancellationToken cancellationToken)
        {
            Reads++;
            return Task.FromResult(Awaiting);
        }

        public Task AcceptAsync(PlatformActorId teacherId, Guid saleId, TeacherSalePaymentMethod method, CancellationToken cancellationToken)
        {
            if (Refusal is not null)
                throw new InvalidOperationException(Refusal);
            Accepted.Add((teacherId, saleId, method));
            return Task.CompletedTask;
        }

        public Task CancelAsync(PlatformActorId teacherId, Guid saleId, CancellationToken cancellationToken)
        {
            if (Refusal is not null)
                throw new InvalidOperationException(Refusal);
            Cancelled.Add(saleId);
            return Task.CompletedTask;
        }
    }

    private sealed class NoPayments : ITeacherPaymentClient
    {
        public Task<IReadOnlyList<HostPaymentView>> GetInWindowAsync(Guid actorId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<HostPaymentView>>([]);

        public Task<IReadOnlyList<HostDebtView>> GetOutstandingInWindowAsync(Guid actorId, DateTimeOffset from, DateTimeOffset to, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<HostDebtView>>([]);

        public Task<IReadOnlyList<HostCreditView>> GetOverSettledAsync(Guid actorId, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<HostCreditView>>([]);
    }
}
