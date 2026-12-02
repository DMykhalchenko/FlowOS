// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Integrations.Application.Commands;
using FlowOS.Modules.Integrations.Application.GoogleBusinessProfile;
using FlowOS.Modules.Integrations.Application.OAuth;
using FlowOS.Modules.Integrations.Application.Queries;
using FlowOS.Modules.Integrations.Application.Security;
using FlowOS.Modules.Integrations.Domain.Entities;
using FlowOS.Modules.Integrations.Domain.Enums;
using FlowOS.Web.Admin;
using FlowOS.Web.Presentation;
using Microsoft.Extensions.DependencyInjection;
using NSubstitute;
using Xunit;

namespace FlowOS.Tests.Component;

// #10258 (G4) — what «Взяти» writes to the space page: only the chosen fields, nothing when none is chosen, and the booking link at the space's own page.
public sealed class GoogleBusinessImportClientTests
{
    private static readonly TenantId Tenant = TenantId.New();
    private static readonly GoogleBusinessLocation Location = new("locations/1", "Простір Дихання", "вул. Петра Сагайдачного, 12", "Київ", "+380 67 123 45 67");

    private readonly IStudioSettingsClient _studio = Substitute.For<IStudioSettingsClient>();
    private readonly IGoogleBusinessProfileClient _google = Substitute.For<IGoogleBusinessProfileClient>();
    private readonly GoogleBusinessImportClient _client;

    public GoogleBusinessImportClientTests()
    {
        var now = new DateTimeOffset(2026, 11, 14, 12, 0, 0, TimeSpan.Zero);
        var account = ExternalAccount.Connect(Tenant, ExternalProvider.Google, ExternalCapability.BusinessProfile, "g-1", "access", "refresh", now.AddHours(1), Guid.NewGuid(), now);
        var accounts = Substitute.For<IExternalAccountRepository>();
        accounts.FindConnectedAsync(Tenant, ExternalProvider.Google, ExternalCapability.BusinessProfile, Arg.Any<CancellationToken>()).Returns(account);
        var encryption = Substitute.For<ICredentialEncryptionService>();
        encryption.Decrypt(Arg.Any<string>(), Arg.Any<TenantId>()).Returns(call => call.Arg<string>());
        _google.GetFirstLocationAsync(Arg.Any<string>(), Arg.Any<CancellationToken>()).Returns(Location);

        var services = new ServiceCollection();
        services.AddSingleton(accounts);
        services.AddSingleton(_google);
        services.AddSingleton(Substitute.For<IGoogleOAuthClient>());
        services.AddSingleton(encryption);
        services.AddSingleton(Substitute.For<IIntegrationEventLogger>());
        services.AddSingleton(TimeProvider.System);
        services.AddScoped<RefreshExternalTokenHandler>();
        services.AddScoped<GoogleBusinessProfileService>();

        var origin = Substitute.For<IPublicOrigin>();
        origin.Origin(Arg.Any<string>()).Returns("https://flowos.in.ua");
        _client = new GoogleBusinessImportClient(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>(), _studio, origin);
    }

    [Fact]
    public async Task Apply_WithOnlyNameAndPhone_RenamesAndSetsThePhone_AndLeavesTheAddressAlone()
    {
        _studio.GetAsync(Tenant, Arg.Any<CancellationToken>()).Returns(new StudioSettingsDto(
            "Стара назва", "стара вулиця", "Львів", null, "https://maps.example/x", "Europe/Kyiv", true, true, 50.1, 30.2));

        await _client.ApplyAsync(Tenant, "owner", new GoogleBusinessImportSelection(Name: true, Address: false, Telephone: true), CancellationToken.None);

        await _studio.Received(1).RenameAsync(Tenant, "Простір Дихання", Arg.Any<CancellationToken>());
        await _studio.DidNotReceiveWithAnyArgs().ChangeAddressAsync(default, default!, default, default, default, default, default, default);
        await _studio.Received(1).UpdateAsync(
            Tenant, "owner", "стара вулиця", "Львів", "+380 67 123 45 67", "https://maps.example/x", "Europe/Kyiv", 50.1, 30.2, Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task Apply_TheAddress_ReplacesStreetAndCity_AndClearsTheOldNoteAndPin()
    {
        await _client.ApplyAsync(Tenant, "owner", new GoogleBusinessImportSelection(Name: false, Address: true, Telephone: false), CancellationToken.None);

        await _studio.Received(1).ChangeAddressAsync(Tenant, "owner", "вул. Петра Сагайдачного, 12", "Київ", null, null, null, Arg.Any<CancellationToken>());
        await _studio.DidNotReceiveWithAnyArgs().RenameAsync(default, default!, default);
    }

    [Fact]
    public async Task Apply_WithNothingChosen_WritesNothingAndDoesNotEvenCallGoogle()
    {
        await _client.ApplyAsync(Tenant, "owner", new GoogleBusinessImportSelection(false, false, false), CancellationToken.None);

        await _google.DidNotReceiveWithAnyArgs().GetFirstLocationAsync(default!, default);
        await _studio.DidNotReceiveWithAnyArgs().RenameAsync(default, default!, default);
    }

    [Fact]
    public async Task SetBookingLink_PointsTheProfileAtTheSpacesPublicPage()
    {
        _studio.GetSlugAsync(Tenant, Arg.Any<CancellationToken>()).Returns("prostir-dykhannia");

        var done = await _client.SetBookingLinkAsync(Tenant, "https://staging.flowos.in.ua/", CancellationToken.None);

        Assert.True(done);
        await _google.Received(1).SetBookingLinkAsync(Arg.Any<string>(), "locations/1", new Uri("https://flowos.in.ua/s/prostir-dykhannia?utm_source=maps&utm_medium=flowos"), Arg.Any<CancellationToken>());
    }

    [Fact]
    public async Task SetBookingLink_ForASpaceWithNoSlug_DoesNothing()
    {
        _studio.GetSlugAsync(Tenant, Arg.Any<CancellationToken>()).Returns((string?)null);

        Assert.False(await _client.SetBookingLinkAsync(Tenant, "https://flowos.in.ua/", CancellationToken.None));
        await _google.DidNotReceiveWithAnyArgs().SetBookingLinkAsync(default!, default!, default!, default);
    }
}
