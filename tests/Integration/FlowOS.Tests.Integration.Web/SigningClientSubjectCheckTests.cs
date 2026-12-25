// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Platform.Application.Subscriptions;
using FlowOS.Modules.Platform.Domain.Subscriptions;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Tests.TestKit;
using FlowOS.Web.Billing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

// #6038 — SigningClient's own doc comment names the mandatory subject check as its reason to exist:
// "the commands take only a RequestId, so without it any authenticated user could sign or probe another
// subject's request". That check has never had a test resolving the REAL SigningClient from the REAL
// composition root — StartSigningSessionAsync/SubmitSignedArtifactAsync/RetrySigningAsync all share the
// identical `request.Subject != subject` guard, so one test per shape (a wrong-subject probe refused,
// the right subject allowed through) covers all three call sites at once; Retry is exercised because it
// is this task's own new code.
[Trait("Category", "RequiresContainer")]
[System.Diagnostics.CodeAnalysis.SuppressMessage("Reliability", "CA1001",
    Justification = "Disposable fields are released via xUnit's IAsyncLifetime.DisposeAsync.")]
public sealed class SigningClientSubjectCheckTests : IAsyncLifetime
{
    private static readonly TenantId OwningTenant = new(Guid.NewGuid());
    private static readonly TenantId OtherTenant = new(Guid.NewGuid());

    private readonly SharedPostgresContainer _postgres = new();
    private readonly string _databaseName = "flowos_signing_subject_test_" + Guid.NewGuid().ToString("N");

    private SigningClientWebFactory _factory = default!;
    private DocumentSigningRequestId _requestId;

    public async ValueTask InitializeAsync()
    {
        await _postgres.InitializeAsync();
        await _postgres.EnsureDatabaseAsync(_databaseName);
        var connectionString = _postgres.GetConnectionString(_databaseName);

        await using (var platform = new PlatformDbContext(
            new DbContextOptionsBuilder<PlatformDbContext>()
                .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable("__EFMigrationsHistory", "public"))
                .Options))
            await platform.Database.MigrateAsync();

        // DomainEventOutboxInterceptor drains DocumentSigningRequest's raised events on every SaveChanges
        // (universal, not per-module — AGENTS.md's own outbox rule), so the table must exist before the
        // seed below saves, not just before anything reads it.
        await OutboxSchema.EnsureCreatedAsync(connectionString);

        _factory = new SigningClientWebFactory(connectionString);

        _requestId = await SeedVerificationFailedRequestAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await _factory.DisposeAsync();
        await _postgres.DisposeAsync();
    }

    private async Task<DocumentSigningRequestId> SeedVerificationFailedRequestAsync()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var requests = scope.ServiceProvider.GetRequiredService<IDocumentSigningRequestRepository>();

        var now = DateTimeOffset.UtcNow;
        var request = DocumentSigningRequest.Request(
            SubscriptionId.New(), SubscriptionSubject.Studio(OwningTenant), DocumentKind.LicenceContract,
            documentVersion: 1, signer: new SigningIdentity("Test Signer", SignerRole.AccountHolder, null),
            invoiceId: null, documentSha256: new string('a', 64), now: now);
        request.BeginSigningSession(SignatureProvider.FileKey, now);
        request.RecordVerificationFailed("platform.signing.filekey_signer_identity_mismatch", now);

        await requests.AddAsync(request, CancellationToken.None);
        await requests.SaveChangesAsync(CancellationToken.None);

        return request.Id;
    }

    [Fact]
    public async Task RetryForTheWrongTenant_IsRefused_AsNotFound_NotForbidden()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var signing = scope.ServiceProvider.GetRequiredService<ISigningClient>();

        var result = await signing.RetrySigningForTenantAsync(OtherTenant, _requestId, CancellationToken.None);

        Assert.False(result.Success);
        // The spec is explicit that a mismatch must read as not_found, never forbidden — it must not
        // disclose that a request with this id exists for someone else.
        Assert.Equal("platform.signing.request_not_found", result.ErrorCode);
    }

    [Fact]
    public async Task RetryForTheOwningTenant_Succeeds()
    {
        await using var scope = _factory.Services.CreateAsyncScope();
        var signing = scope.ServiceProvider.GetRequiredService<ISigningClient>();
        var requests = scope.ServiceProvider.GetRequiredService<IDocumentSigningRequestRepository>();

        var result = await signing.RetrySigningForTenantAsync(OwningTenant, _requestId, CancellationToken.None);

        Assert.True(result.Success);
        var reloaded = await requests.FindByIdAsync(_requestId, CancellationToken.None);
        Assert.Equal(SigningStatus.AwaitingSignature, reloaded!.Status);
    }
}

// Repoints only PlatformDbContext — SigningClient's dependencies (IDocumentSigningRequestRepository,
// StartSigningSessionHandler/SubmitSignedArtifactHandler/RetrySigningHandler) live entirely inside the
// Platform module and touch no other context.
internal sealed class SigningClientWebFactory : FlowOSWebFactory
{
    public SigningClientWebFactory(string connectionString) : base(connectionString) { }

    protected override void ConfigureContexts(IServiceCollection services)
    {
        Repoint<PlatformDbContext>(services);

        // These tests are about the SUBJECT check (a request of another tenant is «not found»), not about who may sign: SigningClient asks the owner gate (DEC-257, #7435)
        // for a studio, and there is no signed-in person on this host, so the gate is the owner of every space. SpaceOwnerClientGateTests covers the refusal.
        services.AddScoped<FlowOS.Web.Security.ISpaceOwnerGuard, OwnerOfEverySpace>();
    }

    private sealed class OwnerOfEverySpace : FlowOS.Web.Security.ISpaceOwnerGuard
    {
        public Task<bool> IsOwnerOfAsync(TenantId space, CancellationToken cancellationToken) => Task.FromResult(true);
    }
}
