using System.Text.Json;
using FlowOS.BuildingBlocks.Application.Platform;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.BuildingBlocks.Infrastructure.Outbox;
using FlowOS.Modules.Conversations.Application;
using FlowOS.Modules.Conversations.Application.Commands;
using FlowOS.Modules.Conversations.Application.Queries;
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using FlowOS.Modules.Conversations.Infrastructure.Persistence;
using FlowOS.Modules.Conversations.Infrastructure.PlatformAdmin;
using FlowOS.Modules.Platform.Domain.Privacy;
using FlowOS.Web.Conversations;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Outbox;

// #7845 (D24-Q7, D38-D1) — a person deletes their account: against the real tables and the real handler the outbox calls. The payload is
// produced by the same serializer call the interceptor uses, so a shape drift in the erasing event fails here and not in production.
[Trait("Category", "RequiresContainer")]
[Collection(OutboxContainerCollection.Name)]
public sealed class ConversationsErasureTests : IClassFixture<OutboxFixture>
{
    private readonly OutboxFixture _db;
    private readonly DomainEventOutboxInterceptor _interceptor = new(TimeProvider.System);

    private readonly PlatformActorId _teacher = PlatformActorId.New();
    private readonly PlatformActorId _student = PlatformActorId.New();
    private readonly TenantId _studio = TenantId.New();
    private readonly PlatformActorId _admin = PlatformActorId.New();

    public ConversationsErasureTests(OutboxFixture db) => _db = db;

    private ConversationParty Teacher => ConversationParty.Person(_teacher);
    private ConversationParty Student => ConversationParty.Person(_student);
    private ConversationParty Studio => ConversationParty.Space(_studio);

    private ConversationsDbContext NewContext() => new(new DbContextOptionsBuilder<ConversationsDbContext>()
        .UseNpgsql(_db.ConnectionString).AddInterceptors(_interceptor).Options);

    private sealed class OpenPlatform : IPlatformWriteBasis
    {
        public Task<ChannelState> GetAsync(PlatformActorId a, PlatformActorId b, CancellationToken cancellationToken) =>
            Task.FromResult(ChannelState.Open);
    }

    private sealed class LinkedTenant : ITenantWriteBasis
    {
        public Task<bool> IsLinkedClientAsync(TenantId space, PlatformActorId person, CancellationToken cancellationToken) =>
            Task.FromResult(true);
    }

    private sealed class Authority(PlatformActorId admin, TenantId space) : ISpaceAuthority
    {
        public Task<bool> IsOwnerOrAdminAsync(PlatformActorId actor, TenantId s, CancellationToken cancellationToken) =>
            Task.FromResult(actor == admin && s == space);

        public Task<IReadOnlyList<PlatformActorId>> GetOwnersAndAdminsAsync(TenantId s, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<PlatformActorId>>(s == space ? [admin] : []);

        public Task<IReadOnlyList<TenantId>> GetSpacesOfAsync(PlatformActorId actor, CancellationToken cancellationToken) =>
            Task.FromResult<IReadOnlyList<TenantId>>(actor == admin ? [space] : []);
    }

    private async Task SendAsync(PlatformActorId author, ConversationParty as_, ConversationParty to, string text)
    {
        await using var db = NewContext();
        await new SendMessageHandler(
                new EfConversationRepository(db),
                new PartyAccess(new Authority(_admin, _studio)),
                new WriteBasisPolicy(new OpenPlatform(), new LinkedTenant()),
                TimeProvider.System)
            .HandleAsync(new SendMessageCommand(author, as_, to, text), default);
    }

    private ConversationsAccountErasureHandler Handler()
    {
        var services = new ServiceCollection();
        services.AddScoped(_ => NewContext());
        services.AddScoped<IConversationRepository, EfConversationRepository>();
        services.AddScoped<IUserMessageTemplateRepository, EfUserMessageTemplateRepository>();
        services.AddScoped<ErasePersonHandler>();
        return new ConversationsAccountErasureHandler(services.BuildServiceProvider().GetRequiredService<IServiceScopeFactory>());
    }

    private static OutboxMessage Completed(PlatformActorId actor, PrivacyRequestType type)
    {
        var evt = new PrivacyRequestCompleted(actor, PrivacyRequestId.New(), type, "operator", DateTimeOffset.UtcNow);
        return OutboxMessage.For(null, evt.GetType().FullName!, JsonSerializer.Serialize(evt, evt.GetType()), DateTimeOffset.UtcNow);
    }

    [Fact]
    public void TheHandler_SubscribesToTheRealEventTypeName() =>
        Assert.Equal(typeof(PrivacyRequestCompleted).FullName, Handler().EventType);

    [Fact]
    public async Task AnAccountDeletion_RedactsTheirTexts_KeepsTheCounterpartsAndLocksTheThread()
    {
        await SendAsync(_teacher, Teacher, Student, "Teacher words");
        await SendAsync(_student, Student, Teacher, "Student words");

        await Handler().HandleAsync(Completed(_student, PrivacyRequestType.AccountDeletion), default);

        await using var read = NewContext();
        var messages = await read.Messages.AsNoTracking().OrderBy(m => m.SentAt).ToListAsync();
        var mine = messages.Where(m => m.Author == _student || m.Author == _teacher).ToList();
        var student = mine.Single(m => m.Author == _student);
        var teacher = mine.Single(m => m.Author == _teacher);
        Assert.True(student.IsRedacted);
        Assert.Equal(string.Empty, student.Text);
        Assert.False(teacher.IsRedacted);
        Assert.Equal("Teacher words", teacher.Text);

        var conversation = await new EfConversationRepository(read).FindByPairAsync(Teacher, Student, default);
        Assert.True(conversation!.IsReadOnly);
        Assert.True(conversation.IsErased(Student));
        Assert.False(conversation.IsErased(Teacher));
    }

    // The outbox delivers at least once: a second delivery changes nothing and does not throw.
    [Fact]
    public async Task ARedeliveredDeletion_ChangesNothing()
    {
        await SendAsync(_student, Student, Teacher, "Words");
        var handler = Handler();
        var message = Completed(_student, PrivacyRequestType.AccountDeletion);

        await handler.HandleAsync(message, default);
        await handler.HandleAsync(message, default);

        await using var read = NewContext();
        Assert.True((await read.Messages.SingleAsync(m => m.Author == _student)).IsRedacted);
    }

    // The same signal carries a data EXPORT too (PrivacyRequestCompleted): only a deletion erases.
    [Fact]
    public async Task ADataExportCompletion_ErasesNothing()
    {
        await SendAsync(_student, Student, Teacher, "Words");

        await Handler().HandleAsync(Completed(_student, PrivacyRequestType.DataExport), default);

        await using var read = NewContext();
        var message = await read.Messages.SingleAsync(m => m.Author == _student);
        Assert.False(message.IsRedacted);
        Assert.Equal("Words", message.Text);
    }

    // The probe reads the erased person as empty: their texts are gone and their side of the thread is marked. The counterpart is not.
    [Fact]
    public async Task AfterTheDeletion_TheProbeReadsTheErasedPersonAsZero_AndTheCounterpartAsNonZero()
    {
        await SendAsync(_teacher, Teacher, Student, "Teacher words");
        await SendAsync(_student, Student, Teacher, "Student words");

        await Handler().HandleAsync(Completed(_student, PrivacyRequestType.AccountDeletion), default);

        await using var read = NewContext();
        var probe = new ConversationsEmptinessProbe(read);
        Assert.Equal(ProbeAnswer.Zero, await probe.ProbeAsync(_student, default));
        Assert.Equal(ProbeAnswer.NonZero, await probe.ProbeAsync(_teacher, default));
    }

    // What an administrator wrote for the space is the space's: deleting the administrator does not blank it or lock the thread.
    [Fact]
    public async Task DeletingAnAdministrator_LeavesTheStudiosWordsAndTheThread()
    {
        await SendAsync(_admin, Studio, Student, "The studio's words");

        await Handler().HandleAsync(Completed(_admin, PrivacyRequestType.AccountDeletion), default);

        await using var read = NewContext();
        var message = await read.Messages.SingleAsync(m => m.Author == _admin);
        Assert.False(message.IsRedacted);
        Assert.False((await new EfConversationRepository(read).FindByPairAsync(Studio, Student, default))!.IsReadOnly);
    }

    [Fact]
    public async Task TheExport_ReadsOwnMessagesFromTheRealTables_AndOnlyTheirOwn()
    {
        await SendAsync(_teacher, Teacher, Student, "Counterpart words");
        await SendAsync(_student, Student, Teacher, "My words");

        await using var read = NewContext();
        var export = await new ExportConversationsHandler(new EfConversationRepository(read), new EfUserMessageTemplateRepository(read))
            .HandleAsync(new ExportConversationsQuery(_student), default);

        Assert.Equal("My words", Assert.Single(export.Messages).Text);
        Assert.Equal(Teacher, Assert.Single(export.Conversations).Counterpart);
    }
}
