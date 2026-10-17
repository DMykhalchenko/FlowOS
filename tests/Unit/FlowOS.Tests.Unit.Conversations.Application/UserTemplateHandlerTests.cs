using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Conversations.Application;
using FlowOS.Modules.Conversations.Application.Commands;
using FlowOS.Modules.Conversations.Application.Queries;
using FlowOS.Modules.Conversations.Domain.Aggregates;
using FlowOS.Modules.Conversations.Domain.ValueObjects;
using Xunit;

namespace FlowOS.Tests.Unit.Conversations.Application;

// #7450 (D24-C3, DEC-363) — a person or a space keeps drafts of text. Access is asked first, every read and write is BY OWNER, the owner-wide
// rules (a limit, a unique title) are the handlers', and a deleted account takes its own templates with it and leaves a space's.
public sealed class UserTemplateHandlerTests
{
    private static readonly DateTimeOffset Now = new(2026, 10, 17, 12, 0, 0, TimeSpan.Zero);

    private readonly FakeUserMessageTemplateRepository _store = new();
    private readonly FakeSpaceAuthority _authority = new();
    private readonly TestTimeProvider _time = new(Now);

    private readonly PlatformActorId _teacher = PlatformActorId.New();
    private readonly PlatformActorId _admin = PlatformActorId.New();
    private readonly TenantId _studio = TenantId.New();

    private ConversationParty Teacher => ConversationParty.Person(_teacher);
    private ConversationParty Studio => ConversationParty.Space(_studio);

    public UserTemplateHandlerTests() => _authority.Allow(_admin, _studio);

    private PartyAccess Access => new(_authority);
    private CreateUserTemplateHandler Creator() => new(_store, Access, _time);
    private UpdateUserTemplateHandler Updater() => new(_store, Access, _time);
    private DeleteUserTemplateHandler Deleter() => new(_store, Access);
    private ListUserTemplatesHandler Lister() => new(_store, Access);

    private static async Task<string> KeyOfAsync(Func<Task> act) =>
        (await Assert.ThrowsAsync<InvalidOperationException>(act)).Message;

    private Task<UserMessageTemplateId> CreateAsync(PlatformActorId by, ConversationParty owner, string title, string body = "Привіт, {{name}}!") =>
        Creator().HandleAsync(new CreateUserTemplateCommand(by, owner, title, body), default);

    [Fact]
    public async Task APersonCreatesATemplateOfTheirOwn_AndSeesItInTheList()
    {
        var id = await CreateAsync(_teacher, Teacher, "Нагадування", "Нагадуємо про {{class}} о {{time}}");

        var list = await Lister().HandleAsync(new ListUserTemplatesQuery(_teacher, Teacher), default);

        var view = Assert.Single(list);
        Assert.Equal((id, "Нагадування"), (view.Id, view.Title));
        Assert.Equal(["class", "time"], view.Substitutions);
        Assert.Equal(Now, view.UpdatedAt);
    }

    [Fact]
    public async Task TheList_StillReadsATemplateWhoseKeyHasSinceLeftTheList()
    {
        await CreateAsync(_teacher, Teacher, "Старий", "Привіт, {{name}}");
        typeof(UserMessageTemplate).GetProperty(nameof(UserMessageTemplate.Body))!.SetValue(_store.Stored[0], "Привіт, {{name}} {{retired}}");

        var list = await Lister().HandleAsync(new ListUserTemplatesQuery(_teacher, Teacher), default);

        Assert.Equal(["name", "retired"], Assert.Single(list).Substitutions);
    }

    [Fact]
    public async Task APersonCannotActAsAnotherPerson_ForTheirTemplates()
    {
        var stranger = PlatformActorId.New();

        var create = await KeyOfAsync(() => CreateAsync(stranger, Teacher, "Чуже"));
        var list = await KeyOfAsync(() => Lister().HandleAsync(new ListUserTemplatesQuery(stranger, Teacher), default));

        Assert.Equal(("conversations.not_a_participant", "conversations.not_a_participant"), (create, list));
        Assert.Empty(_store.Stored);
    }

    [Fact]
    public async Task TheOwnerOrAnAdministratorOfASpace_KeepsAndSeesTheSpacesTemplates_AnyoneElseDoesNot()
    {
        await CreateAsync(_admin, Studio, "Графік");

        var asAdmin = await Lister().HandleAsync(new ListUserTemplatesQuery(_admin, Studio), default);
        var asStranger = await KeyOfAsync(() => Lister().HandleAsync(new ListUserTemplatesQuery(PlatformActorId.New(), Studio), default));

        Assert.Single(asAdmin);
        Assert.Equal("conversations.author_not_authorised_for_space", asStranger);
    }

    [Fact]
    public async Task ThePersonsListAndTheSpacesList_AreSeparate()
    {
        await CreateAsync(_admin, Studio, "Графік");
        await CreateAsync(_admin, ConversationParty.Person(_admin), "Моє");

        var space = await Lister().HandleAsync(new ListUserTemplatesQuery(_admin, Studio), default);
        var own = await Lister().HandleAsync(new ListUserTemplatesQuery(_admin, ConversationParty.Person(_admin)), default);

        Assert.Equal(["Графік"], space.Select(t => t.Title));
        Assert.Equal(["Моє"], own.Select(t => t.Title));
    }

    [Fact]
    public async Task ATitleIsUniquePerOwner_ComparedWithoutCase_ButTwoOwnersMayShareOne()
    {
        await CreateAsync(_teacher, Teacher, "Нагадування");

        var again = await KeyOfAsync(() => CreateAsync(_teacher, Teacher, "  нагадування "));
        await CreateAsync(_admin, Studio, "Нагадування");

        Assert.Equal("conversations.template_title_taken", again);
        Assert.Equal(2, _store.Stored.Count);
    }

    [Fact]
    public async Task ATitleTakenAtTheSameMomentByAnotherRequest_IsTheSameRefusal()
    {
        _store.FailNextSaveWithTitleTaken = true;

        var key = await KeyOfAsync(() => CreateAsync(_teacher, Teacher, "Нагадування"));

        Assert.Equal("conversations.template_title_taken", key);
    }

    [Fact]
    public async Task AnOwnerMayKeepAtMostFiftyTemplates()
    {
        for (var i = 0; i < UserMessageTemplate.MaxPerOwner; i++)
            await CreateAsync(_teacher, Teacher, $"Шаблон {i}");

        var key = await KeyOfAsync(() => CreateAsync(_teacher, Teacher, "Ще один"));

        Assert.Equal("conversations.template_limit_reached", key);
        Assert.Equal(UserMessageTemplate.MaxPerOwner, _store.Stored.Count);
    }

    [Fact]
    public async Task EditingChangesTheTitleAndTheBody_AndMovesTheTime()
    {
        var id = await CreateAsync(_teacher, Teacher, "Нагадування");
        _time.Now = Now.AddHours(2);

        await Updater().HandleAsync(new UpdateUserTemplateCommand(_teacher, Teacher, id, "Нове", "Інший текст, {{space}}"), default);

        var stored = Assert.Single(_store.Stored);
        Assert.Equal(("Нове", "Інший текст, {{space}}", Now.AddHours(2)), (stored.Title, stored.Body, stored.UpdatedAt));
    }

    [Fact]
    public async Task EditingToATitleAnotherTemplateHas_IsRefused_ButKeepingYourOwnTitleIsNot()
    {
        await CreateAsync(_teacher, Teacher, "Перший");
        var second = await CreateAsync(_teacher, Teacher, "Другий");

        var taken = await KeyOfAsync(() => Updater().HandleAsync(new UpdateUserTemplateCommand(_teacher, Teacher, second, "перший", "Текст"), default));
        await Updater().HandleAsync(new UpdateUserTemplateCommand(_teacher, Teacher, second, "Другий", "Новий текст"), default);

        Assert.Equal("conversations.template_title_taken", taken);
    }

    [Fact]
    public async Task ATemplateOfAnotherOwner_IsNotFound_WhetherToEditOrToDelete()
    {
        var spacesTemplate = await CreateAsync(_admin, Studio, "Графік");

        var edit = await KeyOfAsync(() => Updater().HandleAsync(new UpdateUserTemplateCommand(_teacher, Teacher, spacesTemplate, "Мій", "Текст"), default));
        var delete = await KeyOfAsync(() => Deleter().HandleAsync(new DeleteUserTemplateCommand(_teacher, Teacher, spacesTemplate), default));

        Assert.Equal(("conversations.template_not_found", "conversations.template_not_found"), (edit, delete));
        Assert.Single(_store.Stored);
    }

    [Fact]
    public async Task DeletingRemovesTheTemplate()
    {
        var id = await CreateAsync(_teacher, Teacher, "Нагадування");

        await Deleter().HandleAsync(new DeleteUserTemplateCommand(_teacher, Teacher, id), default);

        Assert.Empty(_store.Stored);
    }

    [Fact]
    public async Task ABadBodyOrTitle_IsRefusedWithTheDomainsKey_AndNothingIsStored()
    {
        var empty = await KeyOfAsync(() => CreateAsync(_teacher, Teacher, "Назва", "   "));
        var unknown = await KeyOfAsync(() => CreateAsync(_teacher, Teacher, "Назва", "Привіт, {{surname}}"));
        var noTitle = await KeyOfAsync(() => CreateAsync(_teacher, Teacher, "  ", "Текст"));

        Assert.Equal(
            ("conversations.message_empty", "conversations.template_substitution_unknown", "conversations.template_title_empty"),
            (empty, unknown, noTitle));
        Assert.Empty(_store.Stored);
    }

    [Fact]
    public async Task ErasingAPerson_DeletesTheirTemplates_AndLeavesASpacesAndSomebodyElses()
    {
        await CreateAsync(_teacher, Teacher, "Моє");
        await CreateAsync(_admin, Studio, "Графік");
        await CreateAsync(_admin, ConversationParty.Person(_admin), "Адмінське");

        await new ErasePersonHandler(new FakeConversationRepository(), _store).HandleAsync(new ErasePersonCommand(_teacher), default);

        Assert.Equal(["Адмінське", "Графік"], _store.Stored.Select(t => t.Title).Order());
    }
}
