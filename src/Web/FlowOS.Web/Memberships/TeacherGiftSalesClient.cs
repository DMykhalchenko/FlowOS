// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Memberships.Application.Commands;
using FlowOS.Modules.Memberships.Application.Queries;
using FlowOS.Modules.Memberships.Domain.ValueObjects;
using FlowOS.Modules.Compliance.Application.Commands;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Web.People;
using FlowOS.Web.Scheduling;
using FlowOS.Web.Student;
using Microsoft.AspNetCore.Identity;

namespace FlowOS.Web.Memberships;

// Resolved per operation from a fresh DI child scope (ADR-0014).
public sealed class TeacherGiftSalesClient : ITeacherGiftSalesClient
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly StudioTime _studioTime;

    public TeacherGiftSalesClient(IServiceScopeFactory scopeFactory, StudioTime studioTime)
    {
        _scopeFactory = scopeFactory;
        _studioTime = studioTime;
    }

    public async Task<IReadOnlyList<TeacherGiftSaleRow>> GetAwaitingAsync(PlatformActorId teacherId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var orders = await scope.ServiceProvider.GetRequiredService<GetAwaitingTeacherGiftOrdersHandler>()
            .HandleAsync(new GetAwaitingTeacherGiftOrdersQuery(teacherId), cancellationToken).ConfigureAwait(false);
        if (orders.Count == 0)
            return [];

        var students = scope.ServiceProvider.GetRequiredService<IStudentClient>();
        var rows = new List<TeacherGiftSaleRow>(orders.Count);
        foreach (var order in orders)
        {
            var profile = await students.GetOwnProfileAsync(new PlatformActorId(order.BuyerId), cancellationToken).ConfigureAwait(false);
            rows.Add(new TeacherGiftSaleRow(order, profile?.DisplayName ?? string.Empty));
        }

        return rows;
    }

    public async Task<TeacherGiftBuyerReach> GetBuyerReachAsync(PlatformActorId teacherId, Guid buyerId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var sp = scope.ServiceProvider;
        var buyer = new PlatformActorId(buyerId);
        var permission = await sp.GetRequiredService<GetStudentContactForTeacherHandler>()
            .HandleAsync(new GetStudentContactForTeacherQuery(teacherId, buyer), cancellationToken).ConfigureAwait(false);

        string? phone = null, email = null;
        if (!permission.IsEmpty)
        {
            var account = await sp.GetRequiredService<UserManager<FlowOSUser>>().FindByIdAsync(buyerId.ToString()).ConfigureAwait(false);
            phone = permission.Phone && !string.IsNullOrWhiteSpace(account?.PhoneNumber) ? account.PhoneNumber : null;
            email = permission.Email && !string.IsNullOrWhiteSpace(account?.Email) ? account.Email : null;
            if (phone is not null || email is not null)
                await sp.GetRequiredService<RecordPlatformContactDisclosureHandler>()
                    .HandleAsync(new RecordPlatformContactDisclosureCommand(teacherId, buyer), cancellationToken).ConfigureAwait(false);
        }

        var people = await sp.GetRequiredService<IPeopleClient>()
            .GetTeacherPeopleAsync(teacherId, new PeopleQuery(PeopleRelationFilter.Clients, PeopleStateFilter.All, 0, 500), cancellationToken).ConfigureAwait(false);
        return new TeacherGiftBuyerReach(phone, email, people.Rows.Any(r => r.ActorId == buyer && TeacherStudentSegments.IsListed(r)));
    }

    public async Task AcceptAsync(PlatformActorId teacherId, Guid orderId, TeacherSalePaymentMethod method, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<ConfirmTeacherGiftOrderHandler>()
            .HandleAsync(new ConfirmTeacherGiftOrderCommand(teacherId, new TeacherGiftOrderId(orderId), method, _studioTime.Zone), cancellationToken).ConfigureAwait(false);
    }

    public async Task<IReadOnlyList<TeacherOpenGiftRow>> GetOpenGiftsAsync(PlatformActorId teacherId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        var gifts = await scope.ServiceProvider.GetRequiredService<GetTeacherOpenGiftsHandler>()
            .HandleAsync(new GetTeacherOpenGiftsQuery(teacherId), cancellationToken).ConfigureAwait(false);
        if (gifts.Count == 0)
            return [];

        var students = scope.ServiceProvider.GetRequiredService<IStudentClient>();
        var rows = new List<TeacherOpenGiftRow>(gifts.Count);
        foreach (var gift in gifts)
        {
            var profile = await students.GetOwnProfileAsync(new PlatformActorId(gift.BuyerId), cancellationToken).ConfigureAwait(false);
            rows.Add(new TeacherOpenGiftRow(gift, profile?.DisplayName ?? string.Empty));
        }

        return rows;
    }

    public async Task RefundGiftAsync(PlatformActorId teacherId, Guid giftId, TeacherSalePaymentMethod method, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<RefundTeacherGiftHandler>()
            .HandleAsync(new RefundTeacherGiftCommand(teacherId, new TeacherMembershipGiftId(giftId), method), cancellationToken).ConfigureAwait(false);
    }

    public async Task CancelAsync(PlatformActorId teacherId, Guid orderId, CancellationToken cancellationToken)
    {
        await using var scope = _scopeFactory.CreateAsyncScope();
        await scope.ServiceProvider.GetRequiredService<CancelTeacherGiftOrderHandler>()
            .HandleAsync(new CancelTeacherGiftOrderCommand(teacherId, new TeacherGiftOrderId(orderId)), cancellationToken).ConfigureAwait(false);
    }
}
