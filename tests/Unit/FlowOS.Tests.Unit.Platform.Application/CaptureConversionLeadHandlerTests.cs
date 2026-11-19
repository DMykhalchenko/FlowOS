using FlowOS.BuildingBlocks.Domain.Attribution;
using FlowOS.Modules.Platform.Application.Conversion;
using FlowOS.Modules.Platform.Domain.Conversion;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

public class CaptureConversionLeadHandlerTests
{
    // #7575 — the board's form: dedupe by (Contact, City), the contact normalised.
    [Fact]
    public async Task HandleRequest_PersistsTheApplication()
    {
        var repository = new FakeConversionLeadRepository();
        var handler = new CaptureConversionLeadHandler(repository);

        await handler.HandleAsync(
            new CaptureConversionRequestCommand(ConversionLeadRole.Student, "Простір дихання", "@maria_yoga", "Львів", null),
            CancellationToken.None);

        var lead = Assert.Single(repository.Stored);
        Assert.Equal(ConversionLeadRole.Student, lead.Role);
        Assert.Equal("@maria_yoga", lead.Contact!.Value.Value);
        Assert.Equal(1, repository.SaveCount);
    }

    [Fact]
    public async Task HandleRequest_IsIdempotent_OnSameContactAndCity_WhateverTheCase()
    {
        var repository = new FakeConversionLeadRepository();
        var handler = new CaptureConversionLeadHandler(repository);

        await handler.HandleAsync(
            new CaptureConversionRequestCommand(ConversionLeadRole.Owner, "Простір", "@Maria_Yoga", "Львів", null), CancellationToken.None);
        await handler.HandleAsync(
            new CaptureConversionRequestCommand(ConversionLeadRole.Teacher, "Інший", "@MARIA_yoga", "львів", null), CancellationToken.None);

        Assert.Single(repository.Stored);
        Assert.Equal(1, repository.SaveCount);
    }

    [Fact]
    public async Task HandleRequest_SameContactInAnotherCity_IsAnotherLead()
    {
        var repository = new FakeConversionLeadRepository();
        var handler = new CaptureConversionLeadHandler(repository);

        await handler.HandleAsync(
            new CaptureConversionRequestCommand(ConversionLeadRole.Owner, "Простір", "@maria_yoga", "Львів", null), CancellationToken.None);
        await handler.HandleAsync(
            new CaptureConversionRequestCommand(ConversionLeadRole.Owner, "Простір", "@maria_yoga", "Київ", null), CancellationToken.None);

        Assert.Equal(2, repository.Stored.Count);
    }
}
