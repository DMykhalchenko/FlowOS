using FlowOS.BuildingBlocks.Domain.Attribution;
using FlowOS.Modules.Platform.Application.Conversion;
using FlowOS.Modules.Platform.Domain.Conversion;
using Xunit;

namespace FlowOS.Tests.Unit.Platform.Application;

public class CaptureConversionLeadHandlerTests
{
    [Fact]
    public async Task Handle_PersistsLead_WithAttribution()
    {
        var repository = new FakeConversionLeadRepository();
        var handler = new CaptureConversionLeadHandler(repository);
        var attribution = AttributionInfo.Capture("google", "cpc", null, null, null, "example.com");

        await handler.HandleAsync(
            new CaptureConversionLeadCommand("Margaret", "you@example.com", "Lviv", "Yoga", attribution),
            CancellationToken.None);

        var lead = Assert.Single(repository.Stored);
        Assert.Equal("Lviv", lead.City);
        Assert.Equal("Yoga", lead.Discipline);
        Assert.Equal(attribution, lead.Attribution);
        Assert.Equal(1, repository.SaveCount);
    }

    [Fact]
    public async Task Handle_IsIdempotent_OnSameEmailAndCity()
    {
        var repository = new FakeConversionLeadRepository();
        var handler = new CaptureConversionLeadHandler(repository);

        await handler.HandleAsync(
            new CaptureConversionLeadCommand("Margaret", "you@example.com", "Lviv", "Yoga", null), CancellationToken.None);
        // A double-submit (email case-insensitive via the Email VO) must not create a second lead.
        await handler.HandleAsync(
            new CaptureConversionLeadCommand("Margaret", "YOU@example.com", "Lviv", "Pilates", null), CancellationToken.None);

        Assert.Single(repository.Stored);
        Assert.Equal(1, repository.SaveCount);
    }

    [Fact]
    public async Task Handle_IsIdempotent_OnSameEmailAndCaseVariantCity()
    {
        var repository = new FakeConversionLeadRepository();
        var handler = new CaptureConversionLeadHandler(repository);

        await handler.HandleAsync(
            new CaptureConversionLeadCommand("Margaret", "you@example.com", "Kyiv", null, null), CancellationToken.None);
        // Same person, same city, different casing — must not mint a second lead.
        await handler.HandleAsync(
            new CaptureConversionLeadCommand("Margaret", "you@example.com", "kyiv", null, null), CancellationToken.None);

        Assert.Single(repository.Stored);
        Assert.Equal(1, repository.SaveCount);
    }

    [Fact]
    public async Task Handle_CreatesSeparateLeads_ForSameEmailInDifferentCities()
    {
        var repository = new FakeConversionLeadRepository();
        var handler = new CaptureConversionLeadHandler(repository);

        await handler.HandleAsync(
            new CaptureConversionLeadCommand("Margaret", "you@example.com", "Lviv", null, null), CancellationToken.None);
        await handler.HandleAsync(
            new CaptureConversionLeadCommand("Margaret", "you@example.com", "Kyiv", null, null), CancellationToken.None);

        Assert.Equal(2, repository.Stored.Count);
    }

    [Fact]
    public async Task Handle_Throws_OnInvalidEmail_AndPersistsNothing()
    {
        var repository = new FakeConversionLeadRepository();
        var handler = new CaptureConversionLeadHandler(repository);

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(
            () => handler.HandleAsync(
                new CaptureConversionLeadCommand("Margaret", "not-an-email", "Lviv", null, null), CancellationToken.None));

        Assert.Equal("conversion.email_invalid", ex.Message);
        Assert.Empty(repository.Stored);
        Assert.Equal(0, repository.SaveCount);
    }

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
    public async Task HandleRequest_IsIdempotent_OnSameContactAndCity_WhateverTheCaseOrThePrefix()
    {
        var repository = new FakeConversionLeadRepository();
        var handler = new CaptureConversionLeadHandler(repository);

        await handler.HandleAsync(
            new CaptureConversionRequestCommand(ConversionLeadRole.Owner, "Простір", "@Maria_Yoga", "Львів", null), CancellationToken.None);
        await handler.HandleAsync(
            new CaptureConversionRequestCommand(ConversionLeadRole.Teacher, "Інший", "maria_yoga", "львів", null), CancellationToken.None);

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
