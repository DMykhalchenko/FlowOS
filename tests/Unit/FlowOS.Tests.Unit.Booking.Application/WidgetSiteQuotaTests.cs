// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Application.Entitlements;
using FlowOS.BuildingBlocks.Application.Errors;
using FlowOS.BuildingBlocks.Application.Releases;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Booking.Application.Commands;
using FlowOS.Modules.Booking.Application.Quotas;
using Xunit;

namespace FlowOS.Tests.Unit.Booking.Application;

// D52-X66 / DEC-433 (#12216) — without Pro the booking widget works on one site: a second is refused, a studio that declared more before keeps them,
// and the widget is open to every studio only while Release.Platform.ProLimits is on.
public sealed class WidgetSiteQuotaTests
{
    private static readonly TenantId Studio = TenantId.New();

    private sealed class Flags(bool on) : IReleaseFlagGate
    {
        public bool IsEnabled(ReleaseFlag flag) => on && flag == ReleaseFlags.PlatformProLimits;
    }

    private sealed class Limits(int? limit) : IPlanQuotaQuery
    {
        public Task<int?> LimitAsync(TenantId tenant, QuotaKind kind, CancellationToken cancellationToken) => Task.FromResult(kind == QuotaKind.WidgetSites ? limit : null);
        public Task<int?> LimitAsync(PlatformActorId actor, QuotaKind kind, CancellationToken cancellationToken) => Task.FromResult<int?>(null);
        public int? NewStudioLimit(QuotaKind kind) => limit;
    }

    private static (UpdateBookingWidgetSettingsHandler Update, FakeWidgetSettingsRepository Repo) Build(bool flagOn = true, int? limit = 1, bool pro = false)
    {
        var repo = new FakeWidgetSettingsRepository();
        var entitlements = new WidgetFakeProEntitlement(pro ? [Studio] : []);
        var quota = new WidgetSiteQuota(new Flags(flagOn), new Limits(limit), entitlements);
        return (new UpdateBookingWidgetSettingsHandler(repo, entitlements, null, quota), repo);
    }

    private static Task<Modules.Booking.Application.Queries.BookingWidgetSettingsDto> Add(UpdateBookingWidgetSettingsHandler h, string site) =>
        h.HandleAsync(new AddBookingWidgetOriginCommand(Studio, site), CancellationToken.None);

    [Fact]
    public async Task FirstSite_IsAllowedWithoutPro_AndSecondIsRefused()
    {
        var (update, _) = Build();
        var dto = await Add(update, "https://one.example");
        Assert.Single(dto.Origins);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Add(update, "https://two.example"));
        Assert.Equal(DomainErrorCodes.Platform.QuotaExceededWidgetSites, ex.Message);
    }

    [Fact]
    public async Task ColourAndFirstStep_AreFreeWithTheLimitsOn()
    {
        var (update, _) = Build();
        var dto = await update.HandleAsync(new SetBookingWidgetFirstStepCommand(Studio, Modules.Booking.Domain.ValueObjects.WidgetFirstStep.Teacher), CancellationToken.None);
        Assert.Equal(Modules.Booking.Domain.ValueObjects.WidgetFirstStep.Teacher, dto.FirstStep);
    }

    [Fact]
    public async Task ARepeatOfTheDeclaredSite_IsTheDomainsDuplicate_NotAQuotaRefusal()
    {
        var (update, _) = Build();
        await Add(update, "https://one.example");

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Add(update, "https://one.example"));
        Assert.NotEqual(DomainErrorCodes.Platform.QuotaExceededWidgetSites, ex.Message);
    }

    [Fact]
    public async Task AStudioWithMoreSitesThanTheLimit_KeepsThemAll_AndMayRemoveOne()
    {
        var repo = new FakeWidgetSettingsRepository();
        var proUpdate = new UpdateBookingWidgetSettingsHandler(repo, new WidgetFakeProEntitlement(Studio));
        await Add(proUpdate, "https://one.example");
        await Add(proUpdate, "https://two.example");
        await Add(proUpdate, "https://three.example");
        var quota = new WidgetSiteQuota(new Flags(true), new Limits(1), new WidgetFakeProEntitlement());
        var free = new UpdateBookingWidgetSettingsHandler(repo, new WidgetFakeProEntitlement(), null, quota);

        var reading = await quota.ReadAsync(Studio, 3, CancellationToken.None);
        Assert.True(reading.IsReached);
        var dto = await free.HandleAsync(new RemoveBookingWidgetOriginCommand(Studio, "https://three.example"), CancellationToken.None);
        Assert.Equal(2, dto.Origins.Count);
    }

    [Fact]
    public async Task WithTheFlagOff_TheWidgetIsProOnly_AsBefore()
    {
        var (update, _) = Build(flagOn: false);
        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => Add(update, "https://one.example"));
        Assert.Equal(DomainErrorCodes.Platform.ProRequired, ex.Message);
    }

    [Fact]
    public async Task WithNoLimit_AnyNumberOfSitesIsAllowed()
    {
        var (update, _) = Build(limit: null);
        await Add(update, "https://one.example");
        var dto = await Add(update, "https://two.example");
        Assert.Equal(2, dto.Origins.Count);
    }

    [Fact]
    public async Task MayUse_IsOpenToEveryStudioOnlyWithTheLimitsOn()
    {
        Assert.True(await new WidgetSiteQuota(new Flags(true), new Limits(1), new WidgetFakeProEntitlement()).MayUseAsync(Studio, CancellationToken.None));
        Assert.False(await new WidgetSiteQuota(new Flags(false), new Limits(1), new WidgetFakeProEntitlement()).MayUseAsync(Studio, CancellationToken.None));
        Assert.True(await new WidgetSiteQuota(new Flags(false), new Limits(1), new WidgetFakeProEntitlement(Studio)).MayUseAsync(Studio, CancellationToken.None));
    }
}
