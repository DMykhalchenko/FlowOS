using FlowOS.BuildingBlocks.Domain.Media;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Media;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Domain.Aggregates;
using FlowOS.Modules.Practitioner.Infrastructure.Persistence;
using FlowOS.Web.Seeding;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net;
using System.Security.Claims;
using System.Text.Encodings.Web;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// End-to-end coverage for #1223 (Media epic #1166): the platform-scoped media consumer. An
/// authenticated practitioner uploads an avatar; it is stored under a platform-scoped key
/// (MediaScope.ForPlatform) and served via GET /media/{ref} to the owner. PractitionerDbContext and
/// PlatformDbContext run on EF in-memory with a filesystem media store, so the test needs no container.
///
/// #2681 — the ref now lands on the PERSON (FlowOSUser.AvatarRef), not on the practitioner profile. The
/// route, the auth, the platform-scoped key and the media read are all unchanged, and this test still
/// proves every one of them; what changed is where the pointer is asserted to have been written, which is
/// the whole point of the ruling. Hence the added assertion on the person's own avatar after the upload —
/// a 200 with a well-shaped key would otherwise pass even if nothing had been pointed at it.
/// </summary>
public sealed class PractitionerAvatarEndpointTests(PractitionerAvatarWebFactory factory) : IClassFixture<PractitionerAvatarWebFactory>
{
    private readonly PractitionerAvatarWebFactory _factory = factory;


    [Fact]
    public async Task UploadAvatar_SetsPlatformScopedRef_OnThePerson_AndServesToOwner_ThenClears()
    {
        var actorId = await SeedPersonWithPractitionerProfileAsync();

        using var client = _factory.CreateClient();

        var upload = await client.SendAsync(UploadAvatar(actorId, [9, 8, 7, 6]));
        Assert.Equal(HttpStatusCode.OK, upload.StatusCode);
        var avatarRef = (await upload.Content.ReadFromJsonAsync<AvatarResponse>())!.AvatarRef;
        Assert.False(string.IsNullOrEmpty(avatarRef));

        // Platform-scoped key: "p.{actorId:N}.{random:N}" — proves it is NOT tenant-scoped.
        Assert.StartsWith($"p.{actorId:N}.", avatarRef);

        // The pointer is on the PERSON — which is what makes /me/profile and /practitioner/profile show
        // the one face instead of two that never learn about each other.
        Assert.Equal(avatarRef, await ReadPersonAvatarAsync(actorId));

        var read = await client.SendAsync(Get($"/media/{avatarRef}", actorId));
        Assert.Equal(HttpStatusCode.OK, read.StatusCode);
        Assert.Equal(new byte[] { 9, 8, 7, 6 }, await read.Content.ReadAsByteArrayAsync());

        var cleared = await client.SendAsync(Send(HttpMethod.Delete, "/api/practitioner/profile/avatar", actorId));
        Assert.Equal(HttpStatusCode.OK, cleared.StatusCode);
        Assert.Null((await cleared.Content.ReadFromJsonAsync<AvatarResponse>())!.AvatarRef);
        Assert.Null(await ReadPersonAvatarAsync(actorId));
    }

    // #12132 — a replaced face and a cleared one leave storage with their pointer: an unreferenced file is one no account deletion can find.
    [Fact]
    public async Task ReplacingThenClearingTheAvatar_DeletesEachFileItNoLongerPointsAt()
    {
        var actorId = await SeedPersonWithPractitionerProfileAsync();
        using var client = _factory.CreateClient();

        var first = await UploadAsync(client, actorId, [1, 1]);
        Assert.NotNull(await ReadFileAsync(first));

        var second = await UploadAsync(client, actorId, [2, 2]);
        Assert.NotEqual(first, second);
        Assert.Null(await ReadFileAsync(first));
        Assert.Equal(new byte[] { 2, 2 }, (await ReadFileAsync(second))!.Bytes);

        var cleared = await client.SendAsync(Send(HttpMethod.Delete, "/api/practitioner/profile/avatar", actorId));
        Assert.Equal(HttpStatusCode.OK, cleared.StatusCode);
        Assert.Null(await ReadFileAsync(second));
    }

    private async Task<string> UploadAsync(HttpClient client, Guid actorId, byte[] bytes)
    {
        var upload = await client.SendAsync(UploadAvatar(actorId, bytes));
        Assert.Equal(HttpStatusCode.OK, upload.StatusCode);
        return (await upload.Content.ReadFromJsonAsync<AvatarResponse>())!.AvatarRef!;
    }

    private async Task<MediaContent?> ReadFileAsync(string avatarRef) =>
        await _factory.Services.GetRequiredService<IMediaStore>().GetAsync(MediaRef.From(avatarRef), MediaVariant.Original);

    // The actor is a real person now (the avatar hangs off FlowOSUser), so the identity row has to exist —
    // the practitioner profile alone is no longer enough to hold a face.
    private async Task<Guid> SeedPersonWithPractitionerProfileAsync()
    {
        using var scope = _factory.Services.CreateScope();

        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var email = $"teacher-{Guid.NewGuid():N}@flowos.local";
        var user = FlowOSUser.CreatePlatformUser(SeedPhones.For(email), email);
        user.EmailConfirmed = true;
        var created = await userManager.CreateAsync(user);
        Assert.True(created.Succeeded, string.Join("|", created.Errors.Select(e => e.Description)));

        var repository = scope.ServiceProvider.GetRequiredService<IPractitionerProfileRepository>();
        var profile = PractitionerProfile.Create(new PlatformActorId(user.Id), "Yoga Teacher");
        await repository.AddAsync(profile, default);
        await repository.SaveChangesAsync(default);

        return user.Id;
    }

    private async Task<string?> ReadPersonAvatarAsync(Guid actorId)
    {
        using var scope = _factory.Services.CreateScope();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var user = await userManager.FindByIdAsync(actorId.ToString());
        return user!.AvatarRef;
    }

    private sealed record AvatarResponse(string? AvatarRef);

    private static HttpRequestMessage UploadAvatar(Guid actorId, byte[] bytes)
    {
        var file = new ByteArrayContent(bytes);
        file.Headers.ContentType = new MediaTypeHeaderValue("image/png");
        var form = new MultipartFormDataContent { { file, "file", "avatar.png" } };

        var request = new HttpRequestMessage(HttpMethod.Post, "/api/practitioner/profile/avatar") { Content = form };
        Authenticate(request, actorId);
        return request;
    }

    private static HttpRequestMessage Get(string path, Guid actorId) => Send(HttpMethod.Get, path, actorId);

    private static HttpRequestMessage Send(HttpMethod method, string path, Guid actorId)
    {
        var request = new HttpRequestMessage(method, path);
        Authenticate(request, actorId);
        return request;
    }

    private static void Authenticate(HttpRequestMessage request, Guid actorId) =>
        request.Headers.Add(ActorTestAuthHandler.ActorHeader, actorId.ToString());
}

public sealed class PractitionerAvatarWebFactory : WebApplicationFactory<Program>
{
    private readonly string _root =
        Path.Combine(Path.GetTempPath(), "flowos-practitioner-avatar-tests", Guid.NewGuid().ToString("N"));

    private readonly string _practitionerDbName = "practitioner-" + Guid.NewGuid().ToString("N");
    private readonly string _platformDbName = "platform-" + Guid.NewGuid().ToString("N");

    private readonly IServiceProvider _practitionerEfProvider = NewInMemoryProvider();
    private readonly IServiceProvider _platformEfProvider = NewInMemoryProvider();

    private static IServiceProvider NewInMemoryProvider() =>
        new ServiceCollection().AddEntityFrameworkInMemoryDatabase().BuildServiceProvider();

    private static readonly Dictionary<string, string?> FakeConnectionStrings = new()
    {
        ["ConnectionStrings:Platform"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Attendance"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Booking"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:CRM"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:ContentHub"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Gamification"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Integrations"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:LearningPaths"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Memberships"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Notifications"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Payments"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Scheduling"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Shop"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Telegram"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
    };

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Test");
        builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(
            new Dictionary<string, string?>(FakeConnectionStrings)
            {
                ["Media:Filesystem:RootPath"] = _root,
            }));

        builder.ConfigureTestServices(services =>
        {
            // See MediaServingEndpointTests: error renders need a writable DataProtection key path.
            services.AddDataProtection()
                .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(_root, "dp-keys")))
                .SetApplicationName("FlowOS");

            // Run PractitionerDbContext (platform-scoped) on EF in-memory with its own internal
            // service provider so it does not clash with the app's still-registered Npgsql provider
            // ("single database provider" rule) — mirrors ShopProductImageEndpointTests.
            var descriptors = services
                .Where(d => d.ServiceType == typeof(PractitionerDbContext)
                            || d.ServiceType == typeof(DbContextOptions<PractitionerDbContext>))
                .ToList();

            // #2681 — the avatar now lives on FlowOSUser, so this test touches Identity: PlatformDbContext
            // has to run in-memory too, or the endpoint reaches for a Postgres that is not there.
            descriptors.AddRange(services
                .Where(d => d.ServiceType == typeof(PlatformDbContext)
                            || (d.ServiceType.IsGenericType
                                && d.ServiceType.GetGenericArguments() is [var arg]
                                && arg == typeof(PlatformDbContext))));

            foreach (var descriptor in descriptors)
                services.Remove(descriptor);

            // One internal provider EACH, and each built exactly ONCE (these are fields, not calls inside
            // the lambda — the options lambda runs per DbContext instance, so building a provider in it
            // would hand every context a fresh, empty in-memory store and silently lose the seed).
            // Separate providers because the two contexts configure warnings differently, and EF refuses a
            // setting that "must be constant within a service provider" when two contexts disagree.
            services.AddDbContext<PractitionerDbContext>(options => options
                .UseInMemoryDatabase(_practitionerDbName)
                .UseInternalServiceProvider(_practitionerEfProvider));
            services.AddDbContext<PlatformDbContext>(options => options
                .UseInMemoryDatabase(_platformDbName)
                .UseInternalServiceProvider(_platformEfProvider));

            // Authenticate as the platform actor named in a request header (emits the
            // platform_actor_id claim the practitioner endpoints read).
            services.AddAuthentication(ActorTestAuthHandler.SchemeName)
                .AddScheme<AuthenticationSchemeOptions, ActorTestAuthHandler>(ActorTestAuthHandler.SchemeName, _ => { });
            services.PostConfigure<AuthenticationOptions>(options =>
            {
                options.DefaultAuthenticateScheme = ActorTestAuthHandler.SchemeName;
                options.DefaultChallengeScheme = ActorTestAuthHandler.SchemeName;
                options.DefaultScheme = ActorTestAuthHandler.SchemeName;
            });
        });
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing && Directory.Exists(_root))
            Directory.Delete(_root, recursive: true);
    }
}

internal sealed class ActorTestAuthHandler : AuthenticationHandler<AuthenticationSchemeOptions>
{
    public const string SchemeName = "ActorTest";
    public const string ActorHeader = "X-Test-Actor";

    public ActorTestAuthHandler(
        IOptionsMonitor<AuthenticationSchemeOptions> options,
        ILoggerFactory logger,
        UrlEncoder encoder)
        : base(options, logger, encoder)
    {
    }

    protected override Task<AuthenticateResult> HandleAuthenticateAsync()
    {
        if (!Request.Headers.TryGetValue(ActorHeader, out var actor))
            return Task.FromResult(AuthenticateResult.NoResult());

        var claims = new[]
        {
            new Claim(ClaimTypes.NameIdentifier, actor.ToString()),
            new Claim("platform_actor_id", actor.ToString()),
        };
        var principal = new ClaimsPrincipal(new ClaimsIdentity(claims, SchemeName));
        return Task.FromResult(AuthenticateResult.Success(new AuthenticationTicket(principal, SchemeName)));
    }
}
