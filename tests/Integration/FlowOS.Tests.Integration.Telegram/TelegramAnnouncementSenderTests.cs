// SPDX-License-Identifier: Apache-2.0
using System.Data.Common;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Telegram.Application;
using FlowOS.Modules.Telegram.Domain.Entities;
using FlowOS.Modules.Telegram.Infrastructure;
using FlowOS.Modules.Telegram.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.Logging.Abstractions;
using NSubstitute;
using Telegram.Bot;
using Telegram.Bot.Requests.Abstractions;
using Telegram.Bot.Types;
using Xunit;

namespace FlowOS.Tests.Integration.Telegram;

// #4528 DoD — "a test proving ITelegramAnnouncementSender's implementation never issues a query against
// TelegramIdentityBinding for any code path." A unit test with a mocked DbContext cannot prove this —
// it would only prove the mock wasn't asked the right question. This runs the real Infrastructure class
// against real PostgreSQL and inspects the SQL it actually issued.
[Trait("Category", "RequiresContainer")]
[Collection(TelegramPostgresCollection.Name)]
public sealed class TelegramAnnouncementSenderTests(SharedPostgresContainer postgres) : IAsyncLifetime
{
    private string _connectionString = "";

    public async ValueTask InitializeAsync()
    {
        var databaseName = $"telegram_announcement_sender_{Guid.NewGuid():N}";
        await postgres.EnsureDatabaseAsync(databaseName);
        _connectionString = postgres.GetConnectionString(databaseName);

        await using var ctx = new TelegramDbContext(new DbContextOptionsBuilder<TelegramDbContext>()
            .UseNpgsql(_connectionString).Options);
        await ctx.Database.MigrateAsync();
    }

    public ValueTask DisposeAsync() => ValueTask.CompletedTask;

    private DbContextOptions<TelegramDbContext> Options(RecordingCommandInterceptor? interceptor = null)
    {
        var builder = new DbContextOptionsBuilder<TelegramDbContext>().UseNpgsql(_connectionString);
        if (interceptor is not null)
            builder.AddInterceptors(interceptor);
        return builder.Options;
    }

    [Fact]
    public async Task SendAsync_NeverQueriesTelegramIdentityBindings()
    {
        var tenant = TenantId.New();
        var host = new PlatformActorId(Guid.NewGuid());
        var now = DateTimeOffset.UtcNow;

        await using (var seedCtx = new TelegramDbContext(Options()))
        {
            seedCtx.TelegramAnnouncementChannels.Add(
                TelegramAnnouncementChannel.Register(tenant, 424242L, "Studio Chat", host, now));
            seedCtx.TelegramBotConfigs.Add(TelegramBotConfig.Create(
                tenant, "webhook-token", "webhook-secret", "000000:fake-bot-token", "en", [], now));

            // Also seed a TelegramIdentityBinding for the SAME tenant/chat — the point of this test is
            // not "no such row exists to find", it is "the sender's own query never asks for it", so an
            // identity binding must be present and findABLE for the negative assertion to mean anything.
            seedCtx.TelegramIdentityBindings.Add(TelegramIdentityBinding.CreatePending(
                tenant, telegramUserId: 111L, telegramChatId: 424242L, displayName: "Someone", languageCode: "en"));

            await seedCtx.SaveChangesAsync();
        }

        var interceptor = new RecordingCommandInterceptor();
        await using var ctx = new TelegramDbContext(Options(interceptor));

        // #5197: the outbound call is STUBBED, not raced. This used to run against a 2-second deadline,
        // on the reasoning that the sandbox cannot reach Telegram so the token would cancel the network
        // call quickly and deterministically. It does not cancel only the network call — measured, the
        // cancellation lands inside Npgsql.NpgsqlCommand.ExecuteReader, i.e. on the EF queries this test
        // exists to inspect, and those run OUTSIDE SendAsync's try/catch. So on a machine slow enough
        // (a loaded CI runner) the test errored with OperationCanceledException instead of asserting
        // anything, and the red landed on whichever PR was in flight. There is now no clock in this
        // test at all.
        var botClient = Substitute.For<ITelegramBotClient>();
        botClient.SendRequest<Message>(Arg.Any<IRequest<Message>>(), Arg.Any<CancellationToken>())
            .Returns(new Message());

        var sender = new TelegramAnnouncementSender(
            ctx, NullLogger<TelegramAnnouncementSender>.Instance, new NoopAnnouncementTemplateResolver(),
            _ => botClient);

        await sender.SendAsync(
            tenant, 424242L, TelegramAnnouncementTemplateKey.ClassScheduled, null, CancellationToken.None);

        Assert.DoesNotContain(interceptor.CommandTexts, sql =>
            sql.Contains("telegram_identity_bindings", StringComparison.OrdinalIgnoreCase));

        // Control: the interceptor DOES see queries (against announcement_channels/bot_configs), so an
        // empty capture list would be a broken probe, not a passing test.
        Assert.NotEmpty(interceptor.CommandTexts);
    }

    [Fact]
    public async Task SendAsync_RefusesAChatThatIsNotARegisteredActiveChannel()
    {
        var tenant = TenantId.New();
        var now = DateTimeOffset.UtcNow;

        await using var ctx = new TelegramDbContext(Options());
        ctx.TelegramBotConfigs.Add(TelegramBotConfig.Create(
            tenant, "webhook-token-2", "webhook-secret-2", "000000:fake-bot-token", "en", [], now));
        await ctx.SaveChangesAsync();

        var interceptor = new RecordingCommandInterceptor();
        await using var checkCtx = new TelegramDbContext(Options(interceptor));
        var sender = new TelegramAnnouncementSender(
            checkCtx, NullLogger<TelegramAnnouncementSender>.Instance, new NoopAnnouncementTemplateResolver());

        // No exception is the assertion here: an unregistered chat id must be refused quietly (logged,
        // not thrown) — the same posture as "no active bot config" in TelegramNotificationSender.
        await sender.SendAsync(
            tenant, 999L, TelegramAnnouncementTemplateKey.ClassCancelled, null, CancellationToken.None);
    }

    private sealed class NoopAnnouncementTemplateResolver : ITelegramAnnouncementTemplateResolver
    {
        public string Resolve(
            TelegramAnnouncementTemplateKey templateKey, string locale,
            IReadOnlyDictionary<string, string>? parameters = null) => "text";
    }

    // Covers all six EF command shapes: AnyAsync/CountAsync compile to a scalar query, not a reader —
    // and every call site in TelegramAnnouncementSender is async, so the SYNC overrides alone never
    // fire (caught in review: the first version of this interceptor overrode only the sync methods and
    // silently captured nothing, which would have made an empty capture list look identical to a real
    // "no query touched TelegramIdentityBinding" pass).
    private sealed class RecordingCommandInterceptor : DbCommandInterceptor
    {
        public List<string> CommandTexts { get; } = [];

        public override InterceptionResult<DbDataReader> ReaderExecuting(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result)
        {
            CommandTexts.Add(command.CommandText);
            return base.ReaderExecuting(command, eventData, result);
        }

        public override ValueTask<InterceptionResult<DbDataReader>> ReaderExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<DbDataReader> result,
            CancellationToken cancellationToken = default)
        {
            CommandTexts.Add(command.CommandText);
            return base.ReaderExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override InterceptionResult<object> ScalarExecuting(
            DbCommand command, CommandEventData eventData, InterceptionResult<object> result)
        {
            CommandTexts.Add(command.CommandText);
            return base.ScalarExecuting(command, eventData, result);
        }

        public override ValueTask<InterceptionResult<object>> ScalarExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<object> result,
            CancellationToken cancellationToken = default)
        {
            CommandTexts.Add(command.CommandText);
            return base.ScalarExecutingAsync(command, eventData, result, cancellationToken);
        }

        public override InterceptionResult<int> NonQueryExecuting(
            DbCommand command, CommandEventData eventData, InterceptionResult<int> result)
        {
            CommandTexts.Add(command.CommandText);
            return base.NonQueryExecuting(command, eventData, result);
        }

        public override ValueTask<InterceptionResult<int>> NonQueryExecutingAsync(
            DbCommand command, CommandEventData eventData, InterceptionResult<int> result,
            CancellationToken cancellationToken = default)
        {
            CommandTexts.Add(command.CommandText);
            return base.NonQueryExecutingAsync(command, eventData, result, cancellationToken);
        }
    }
}
