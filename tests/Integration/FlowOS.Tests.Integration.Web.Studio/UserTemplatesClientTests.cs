// SPDX-License-Identifier: Apache-2.0
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.BuildingBlocks.Domain.Tenancy;
using FlowOS.Modules.Conversations.Infrastructure.Persistence;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Tests.TestKit;
using FlowOS.Web.Conversations;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// #7450 (D24-C3, DEC-363) — the Web client of user templates through the REAL host: the real authority (a Host account of the tenant) and the real
/// store. What is checked is the glue — a person's own templates and a space's are separate lists, only the owner or an administrator reaches the
/// space's, another owner's template is NotFound, and a refusal comes back as its key.
/// </summary>
[Trait("Category", "RequiresContainer")]
public sealed class UserTemplatesClientTests(ScenarioWorld world) : IClassFixture<ScenarioWorld>
{
    private sealed record World(PublicRoutesWebFactory Factory, TenantId Studio, PlatformActorId Host, IUserTemplatesClient Client);

    private static async Task<PlatformActorId> SeedHostAsync(IServiceProvider services, TenantId studio)
    {
        await using var scope = services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<PlatformDbContext>();
        var phoneTail = System.Security.Cryptography.RandomNumberGenerator.GetInt32(1_000_000, 9_999_999);
        var user = FlowOSUser.CreateTenantUser(AccountPhoneKey.Create($"+38067{phoneTail}"), studio, $"{Guid.NewGuid():N}@example.com");
        user.NormalizedUserName = user.UserName!.ToUpperInvariant();
        user.NormalizedEmail = user.Email!.ToUpperInvariant();
        db.Users.Add(user);
        var role = await db.Roles.SingleOrDefaultAsync(r => r.Name == FlowOSRoles.Host);
        if (role is null)
        {
            role = new FlowOSRole(FlowOSRoles.Host) { NormalizedName = FlowOSRoles.Host.ToUpperInvariant() };
            db.Roles.Add(role);
            await db.SaveChangesAsync();
        }

        db.UserRoles.Add(new IdentityUserRole<Guid> { UserId = user.Id, RoleId = role.Id });
        await db.SaveChangesAsync();
        return new PlatformActorId(user.Id);
    }

    private async Task<World> BuildAsync()
    {
        var factory = new PublicRoutesWebFactory(world.ConnectionString);
        await using (var scope = factory.Services.CreateAsyncScope())
            await scope.ServiceProvider.GetRequiredService<ConversationsDbContext>().Database.MigrateAsync();

        var studio = TenantId.New();
        var host = await SeedHostAsync(factory.Services, studio);
        return new World(factory, studio, host, factory.Services.GetRequiredService<IUserTemplatesClient>());
    }

    [Fact]
    public async Task APersonKeepsTheirOwnTemplates_AndTheSpacesAreAnotherList()
    {
        var w = await BuildAsync();
        using var _ = w.Factory;

        await w.Client.CreateAsync(w.Host.Value, null, "Моє", "Привіт, {{name}}", default);
        await w.Client.CreateAsync(w.Host.Value, w.Studio.Value, "Графік", "Чекаємо на {{class}} о {{time}}", default);

        var own = (await w.Client.ListAsync(w.Host.Value, null, default)).Value!;
        var space = (await w.Client.ListAsync(w.Host.Value, w.Studio.Value, default)).Value!;

        Assert.Equal(["Моє"], own.Select(t => t.Title));
        Assert.Equal(["Графік"], space.Select(t => t.Title));
        Assert.Equal(["class", "time"], space[0].Substitutions);
    }

    [Fact]
    public async Task ASpacesTemplates_AreReachedOnlyByItsOwnerOrAnAdministrator()
    {
        var w = await BuildAsync();
        using var _ = w.Factory;
        await w.Client.CreateAsync(w.Host.Value, w.Studio.Value, "Графік", "Текст", default);
        var stranger = PlatformActorId.New().Value;

        var list = await w.Client.ListAsync(stranger, w.Studio.Value, default);
        var create = await w.Client.CreateAsync(stranger, w.Studio.Value, "Чуже", "Текст", default);

        Assert.Equal((ConversationsResultKind.Refused, ConversationsResultKind.Refused), (list.Kind, create.Kind));
        Assert.Equal("conversations.author_not_authorised_for_space", list.Message);
        Assert.Single((await w.Client.ListAsync(w.Host.Value, w.Studio.Value, default)).Value!);
    }

    [Fact]
    public async Task EditAndDelete_WorkByOwner_AndAnotherOwnersTemplateIsNotFound()
    {
        var w = await BuildAsync();
        using var _ = w.Factory;
        var id = (await w.Client.CreateAsync(w.Host.Value, w.Studio.Value, "Графік", "Текст", default)).Value;

        var asPerson = await w.Client.UpdateAsync(w.Host.Value, null, id, "Моє", "Текст", default);
        var edited = await w.Client.UpdateAsync(w.Host.Value, w.Studio.Value, id, "Розклад", "Новий текст", default);
        var wrongOwnerDelete = await w.Client.DeleteAsync(w.Host.Value, null, id, default);
        var deleted = await w.Client.DeleteAsync(w.Host.Value, w.Studio.Value, id, default);

        Assert.Equal(ConversationsResultKind.NotFound, asPerson.Kind);
        Assert.Equal(ConversationsResultKind.Success, edited.Kind);
        Assert.Equal(ConversationsResultKind.NotFound, wrongOwnerDelete.Kind);
        Assert.Equal(ConversationsResultKind.Success, deleted.Kind);
        Assert.Empty((await w.Client.ListAsync(w.Host.Value, w.Studio.Value, default)).Value!);
    }

    [Fact]
    public async Task ARefusal_ComesBackAsItsKey_ForATakenTitleAndAnUnknownSubstitution()
    {
        var w = await BuildAsync();
        using var _ = w.Factory;
        await w.Client.CreateAsync(w.Host.Value, null, "Моє", "Текст", default);

        var taken = await w.Client.CreateAsync(w.Host.Value, null, " моє ", "Інший", default);
        var unknown = await w.Client.CreateAsync(w.Host.Value, null, "Нове", "Привіт, {{surname}}", default);

        Assert.Equal((ConversationsResultKind.Refused, "conversations.template_title_taken"), (taken.Kind, taken.Message));
        Assert.Equal((ConversationsResultKind.Refused, "conversations.template_substitution_unknown"), (unknown.Kind, unknown.Message));
    }
}
