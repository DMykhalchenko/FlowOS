// SPDX-License-Identifier: Apache-2.0
using System.Text.Json;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Notifications.Application.Commands;
using FlowOS.Modules.Notifications.Application.Queries;
using FlowOS.Modules.Notifications.Domain.ActionItems;
using FlowOS.Modules.Notifications.Domain.ValueObjects;
using FlowOS.Modules.Notifications.Infrastructure.Persistence;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.Events;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Web.Notifications.ActionItems;
using Microsoft.EntityFrameworkCore;
using Xunit;

namespace FlowOS.Tests.Component;

// D52-X63c (#12156, layer 4) — how a space's request for a teacher stands in «Потребує дії»: who it closes for, its sheet, its verb and its sentence once closed.
public sealed class TeacherSeekActionItemTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2099, 5, 25, 12, 0, 0, TimeSpan.Zero);

    private readonly NotificationsDbContext _notifications = new(
        new DbContextOptionsBuilder<NotificationsDbContext>().UseInMemoryDatabase(Guid.NewGuid().ToString()).Options);

    private readonly FixedTime _time = new(Now);
    private readonly PlatformActorId _teacher = PlatformActorId.New();
    private readonly PlatformActorId _other = PlatformActorId.New();

    public void Dispose() => _notifications.Dispose();

    private ActionItemRepository Items() => new(_notifications);

    private Task SendAsync<TEvent>(ActionItemOutboxHandler<TEvent> handler, TEvent domainEvent) =>
        handler.HandleAsync(OutboxMessage.For(TenantId.Platform, typeof(TEvent).FullName!, JsonSerializer.Serialize(domainEvent), Now), CancellationToken.None);

    private static TeacherSeekRequest Ask() => TeacherSeekRequest.Publish(
        TenantId.New(), PlatformActorId.New(), "Vinyasa", new SeekWhen(SeekDays.Tuesday, PartsOfDay.Evening, null),
        SessionInterestRequest.DefaultFormat, TeacherSeekArrangement.InSchedule, null, Now);

    private Task OpenRowAsync(TeacherSeekRequest request, PlatformActorId teacher) => new CreateActionItemHandler(Items()).HandleAsync(
        new CreateActionItemCommand(
            null, ActionItemRecipient.From(RecipientRef.ForActor(teacher.Value)), ActionItemType.TeacherSeekRequest, ActionItemSubjectKind.TeacherSeekRequest,
            request.Id.Value, Now, null, null, Now),
        CancellationToken.None);

    private Task<List<ActionItem>> AllAsync() => _notifications.ActionItems.AsNoTracking().ToListAsync();

    [Fact]
    public async Task TheTeachersAnswer_ClosesOnlyTheirOwnRow_AsDone()
    {
        var request = Ask();
        await OpenRowAsync(request, _teacher);
        await OpenRowAsync(request, _other);

        await SendAsync(
            new TeacherSeekRespondedActionItemHandler(new ResolveActionItemsHandler(Items()), _time),
            new TeacherSeekResponded(request.Id, request.TenantId, _teacher, Now));

        var rows = await AllAsync();
        Assert.Equal(2, rows.Count);
        Assert.Equal(ActionItemStatus.Done, Assert.Single(rows, r => r.RecipientRef.Contains(_teacher.Value.ToString())).Status);
        Assert.Equal(ActionItemStatus.Open, Assert.Single(rows, r => r.RecipientRef.Contains(_other.Value.ToString())).Status);
    }

    [Fact]
    public async Task AWithdrawnRequest_ClosesEveryRow_AsOneNobodyAnswered()
    {
        var request = Ask();
        await OpenRowAsync(request, _teacher);
        await OpenRowAsync(request, _other);
        request.Withdraw(Now);

        await SendAsync(new TeacherSeekWithdrawnActionItemHandler(new ResolveActionItemsHandler(Items()), _time), request.DomainEvents.OfType<TeacherSeekRequestWithdrawn>().Single());

        Assert.All(await AllAsync(), r => Assert.Equal(ActionItemStatus.Expired, r.Status));
    }

    [Fact]
    public async Task AnExpiredRequest_ClosesEveryRow_AsOneNobodyAnswered()
    {
        var request = Ask();
        await OpenRowAsync(request, _teacher);
        request.Expire(Now.AddDays(31));

        await SendAsync(new TeacherSeekExpiredActionItemHandler(new ResolveActionItemsHandler(Items()), _time), request.DomainEvents.OfType<TeacherSeekRequestExpired>().Single());

        Assert.Equal(ActionItemStatus.Expired, Assert.Single(await AllAsync()).Status);
    }

    [Fact]
    public async Task AnOpenedRow_IsOnePerTeacherAndRequest_AndCarriesNoTenant()
    {
        var request = Ask();
        await OpenRowAsync(request, _teacher);
        await OpenRowAsync(request, _teacher);

        var item = Assert.Single(await AllAsync());
        Assert.Null(item.TenantId);
        Assert.Equal(request.Id.Value, item.SubjectId);
    }

    private static ActionItemRow Row() => new(
        new ActionItemDto(Guid.NewGuid(), ActionItemType.TeacherSeekRequest, ActionItemSubjectKind.TeacherSeekRequest, Guid.NewGuid(),
            null, DateTimeOffset.UnixEpoch, null, ActionItemStatus.Open, null, false, null),
        "Vinyasa", null, Note: "Простір шукає");

    [Fact]
    public void TheRow_OpensTheRequestsSheet()
    {
        Assert.Equal(ActionItemSheetKind.TeacherSeekRequest, ActionItemSheets.KindOf(Row()));
        Assert.True(Row().IsControl);
    }

    [Fact]
    public void TheRow_AsksToLook_AndClosesAsAnswered()
    {
        Assert.Equal("Actual.Actions.Verb.View", ActionItemPresentation.VerbKey(Row().Item));
        Assert.Equal("MyNotifications.Action.DoneTeacherSeek", ActionItemPresentation.DoneKey(Row().Item with { Status = ActionItemStatus.Done }));
    }

    private sealed class FixedTime(DateTimeOffset now) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => now;
    }
}
