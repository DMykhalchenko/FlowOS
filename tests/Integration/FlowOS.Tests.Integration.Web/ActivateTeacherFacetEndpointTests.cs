using System.Reflection;
using FlowOS.BuildingBlocks.Domain.Contact;
using FlowOS.BuildingBlocks.Domain.Platform;
using FlowOS.Modules.Platform.Domain.Identity;
using FlowOS.Modules.Platform.Infrastructure.Persistence;
using FlowOS.Modules.Practitioner.Application.Queries;
using FlowOS.Modules.Practitioner.Infrastructure.Persistence;
using FlowOS.Modules.Relationships.Application.Queries;
using FlowOS.Modules.Relationships.Domain.Aggregates;
using FlowOS.Modules.Relationships.Domain.ValueObjects;
using FlowOS.Modules.Relationships.Infrastructure.Persistence;
using FlowOS.Web.Seeding;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using System.Net;
using Xunit;

namespace FlowOS.Tests.Integration.Web;

/// <summary>
/// #2777 — ACTIVATING A FACET MUST MAKE IT ACTIVE. The endpoint granted the Teacher role and left
/// <c>ActiveFacetRole</c> null, so <c>MainLayout</c> fell through to <c>held[0]</c> — always Student — and the
/// teacher we had just made was served the student shell. Forever, silently: nothing points a person at the
/// facet switcher in the header, and pressing "become a teacher" IS the explicit choice; there is no second,
/// more explicit one coming. The creator half of the product therefore had no door — not for a person, and
/// not for the screenshot harness, which had been photographing the student view of every seeded practitioner
/// and reporting it green. Six of the twelve bugs in the #1612 wave had piled up behind that missing door.
///
/// <para>
/// This test drives the REAL endpoint rather than asserting the database column, and that is deliberate
/// (Tesseract's condition, and it is the right one): the demo seed writes <c>ActiveFacetRole</c> directly via
/// <c>UserManager</c>, bypassing this handler entirely. A test that asserted the column could therefore be
/// held green BY THE FIXTURE while the real door stayed shut — a green fixture propping up a broken product,
/// which is the exact failure mode we are here to remove.
/// </para>
/// </summary>
public sealed class ActivateTeacherFacetEndpointTests(ActivateTeacherWebFactory factory) : IClassFixture<ActivateTeacherWebFactory>
{
    private readonly ActivateTeacherWebFactory _factory = factory.ResetPlatformStore();


    // One address per test: the practitioner store outlives a single test, and a taken address is refused (that is the point of the sheet).
    private readonly string _slug = $"olena-{Guid.NewGuid():N}";

    // #8497 — what the BecomeTeacher sheet posts: the disciplines, the public address and the city.
    private FormUrlEncodedContent SheetForm() => new(
    [
        new KeyValuePair<string, string>("discipline", "Vinyasa"),
        new KeyValuePair<string, string>("slug", _slug),
        new KeyValuePair<string, string>("city", "Київ"),
    ]);

    [Fact]
    public async Task ActivateTeacher_MakesTheTeacherFacetActive_NotMerelyHeld()
    {
        var userId = await SeedStudentOnlyUserAsync();

        using var client = _factory.CreateClient(
            new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var request = new HttpRequestMessage(HttpMethod.Post, "/account/activate-teacher")
        {
            Content = SheetForm(),
        };
        request.Headers.Add(SeededUserAuthHandler.UserIdHeader, userId.ToString());
        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal($"/me/feed?teacher_welcome={_slug}", response.Headers.Location?.OriginalString);

        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var user = await users.FindByIdAsync(userId.ToString());

        Assert.NotNull(user);
        Assert.True(await users.IsInRoleAsync(user!, FlowOSRoles.Teacher));

        // The line that was missing. Holding the role is not wearing it: without this, MainLayout hands the
        // new teacher the Student shell and every creator surface they just signed up for is unreachable.
        Assert.Equal(FlowOSRoles.Teacher, user!.ActiveFacetRole);
    }

    // The student facet is not lost by becoming a teacher — a person is not a hat. This pins the OTHER half
    // of the rule, so a future "fix" cannot make the facet exclusive rather than active.
    //
    // The Teacher assertions here are not redundant with the test above: they are what makes this test
    // capable of failing. Asserting ONLY "still a Student" would pass without the endpoint ever running —
    // the seed already made them a Student — so it would be green on a request that 302'd to the sign-in
    // page. It was, until this comment's commit.
    [Fact]
    public async Task ActivateTeacher_KeepsTheStudentFacetHeld()
    {
        var userId = await SeedStudentOnlyUserAsync();

        using var client = _factory.CreateClient(
            new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var request = new HttpRequestMessage(HttpMethod.Post, "/account/activate-teacher")
        {
            Content = SheetForm(),
        };
        request.Headers.Add(SeededUserAuthHandler.UserIdHeader, userId.ToString());
        var response = await client.SendAsync(request);

        Assert.Equal($"/me/feed?teacher_welcome={_slug}", response.Headers.Location?.OriginalString);

        using var scope = _factory.Services.CreateScope();
        var users = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();
        var user = await users.FindByIdAsync(userId.ToString());

        Assert.True(await users.IsInRoleAsync(user!, FlowOSRoles.Teacher));
        Assert.True(await users.IsInRoleAsync(user!, FlowOSRoles.Student));
    }

    // #4375 — the account's real name (from registration) must become the practitioner's display name,
    // not a fabricated fallback derived from the email local-part. Every account is provisioned as a
    // Student at registration WITH the person's own name (HandleRegister), so that StudentProfile is the
    // account's real name — and it must win here even though the user's email carries a different local
    // part, which is exactly what the pre-fix code silently used instead.
    [Fact]
    public async Task ActivateTeacher_UsesTheStudentProfilesRealDisplayName_NotTheEmailLocalPart()
    {
        const string RealName = "Тесеракт QA Викладач";
        var userId = await SeedStudentOnlyUserAsync(RealName);

        using var client = _factory.CreateClient(
            new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var request = new HttpRequestMessage(HttpMethod.Post, "/account/activate-teacher")
        {
            Content = SheetForm(),
        };
        request.Headers.Add(SeededUserAuthHandler.UserIdHeader, userId.ToString());
        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var practitionerRepo = scope.ServiceProvider.GetRequiredService<IPractitionerProfileRepository>();
        var profile = await practitionerRepo.FindByActorAsync(PlatformActorId.From(userId), CancellationToken.None);

        Assert.NotNull(profile);
        Assert.Equal(RealName, profile!.DisplayName);
        Assert.DoesNotContain("becoming-teacher", profile.DisplayName);
    }

    // #5737 — a StudentProfile whose own DisplayName is itself email-shaped (a pre-existing row from
    // before that field was guarded, or any other door that still lets one through) must not carry
    // through unchanged: PractitionerProfile.Create refuses an email-shaped name outright, and this
    // endpoint has nothing to recover with once that throws. Treated the same as "genuinely absent" —
    // the email local-part fallback, not a 500.
    [Fact]
    public async Task ActivateTeacher_WhenStudentProfilesDisplayNameLooksLikeEmail_FallsBackToLocalPart()
    {
        var email = $"stand.student-{Guid.NewGuid():N}@demo.flowos.ua";
        var userId = await SeedStudentOnlyUserAsync(email, email);

        using var client = _factory.CreateClient(
            new WebApplicationFactoryClientOptions { AllowAutoRedirect = false });

        var request = new HttpRequestMessage(HttpMethod.Post, "/account/activate-teacher")
        {
            Content = SheetForm(),
        };
        request.Headers.Add(SeededUserAuthHandler.UserIdHeader, userId.ToString());
        var response = await client.SendAsync(request);

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);

        using var scope = _factory.Services.CreateScope();
        var practitionerRepo = scope.ServiceProvider.GetRequiredService<IPractitionerProfileRepository>();
        var profile = await practitionerRepo.FindByActorAsync(PlatformActorId.From(userId), CancellationToken.None);

        Assert.NotNull(profile);
        Assert.DoesNotContain("@", profile!.DisplayName);
    }

    private async Task<Guid> SeedStudentOnlyUserAsync(
        string? realDisplayName = null, string? email = null)
    {
        using var scope = _factory.Services.CreateScope();
        var roleManager = scope.ServiceProvider.GetRequiredService<RoleManager<FlowOSRole>>();
        var userManager = scope.ServiceProvider.GetRequiredService<UserManager<FlowOSUser>>();

        if (!await roleManager.RoleExistsAsync(FlowOSRoles.Student))
            await roleManager.CreateAsync(new FlowOSRole(FlowOSRoles.Student));

        email ??= $"becoming-teacher-{Guid.NewGuid():N}@flowos.local";

        var user = FlowOSUser.CreatePlatformUser(SeedPhones.For(email), email);
        user.EmailConfirmed = true;
        var created = await userManager.CreateAsync(user);
        Assert.True(created.Succeeded, string.Join("|", created.Errors.Select(e => e.Description)));
        await userManager.AddToRoleAsync(user, FlowOSRoles.Student);

        Assert.Null(user.ActiveFacetRole);

        if (realDisplayName is not null)
        {
            var studentRepo = scope.ServiceProvider.GetRequiredService<IStudentProfileRepository>();
            var actorId = PlatformActorId.From(user.Id);
            // #5806 — StudentProfile.Provision now refuses an email-shaped name at the write boundary, the
            // exact door this fixture used to walk through to simulate a legacy row written before that
            // guard existed. Provision can no longer produce that state, so this constructs it the way the
            // guard's own comment describes such a row arriving: bypassing the aggregate's factory entirely.
            var studentProfile = PublicDisplayName.LooksLikeEmail(realDisplayName)
                ? CreateGrandfatheredEmailShapedStudentProfile(actorId, realDisplayName)
                : StudentProfile.Provision(actorId, realDisplayName);
            await studentRepo.AddAsync(studentProfile, CancellationToken.None);
            await studentRepo.SaveChangesAsync(CancellationToken.None);
        }

        return user.Id;
    }

    private static StudentProfile CreateGrandfatheredEmailShapedStudentProfile(PlatformActorId actorId, string displayName)
    {
        var ctor = typeof(StudentProfile).GetConstructor(
            BindingFlags.NonPublic | BindingFlags.Instance,
            null,
            [typeof(StudentProfileId), typeof(PlatformActorId), typeof(string)],
            null)!;
        var profile = (StudentProfile)ctor.Invoke([StudentProfileId.New(), actorId, displayName]);
        typeof(StudentProfile).GetProperty(nameof(StudentProfile.CreatedAtUtc))!.SetValue(profile, DateTimeOffset.UtcNow);
        return profile;
    }
}

public sealed class ActivateTeacherWebFactory : WebApplicationFactory<Program>
{
    private readonly string _keyRoot =
        Path.Combine(Path.GetTempPath(), "flowos-activate-teacher-tests", Guid.NewGuid().ToString("N"));

    private readonly string _platformDbName = "platform-" + Guid.NewGuid().ToString("N");
    private readonly string _practitionerDbName = "practitioner-" + Guid.NewGuid().ToString("N");
    private readonly string _relationshipsDbName = "relationships-" + Guid.NewGuid().ToString("N");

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
        ["ConnectionStrings:Practitioner"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Scheduling"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Shop"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
        ["ConnectionStrings:Telegram"] = "Host=localhost;Database=test;Username=flowos;Password=flowos_dev",
    };

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment("Test");
        builder.ConfigureAppConfiguration(config => config.AddInMemoryCollection(FakeConnectionStrings));

        builder.ConfigureTestServices(services =>
        {
            services.AddDataProtection()
                .PersistKeysToFileSystem(new DirectoryInfo(Path.Combine(_keyRoot, "dp-keys")))
                .SetApplicationName("FlowOS");

            // Teacher activation touches Identity (PlatformDbContext) and creates the practitioner profile
            // (PractitionerDbContext). Both run in-memory, so this needs no container. See
            // ActivateHostEndpointTests for why the isolated provider is required.
            var inMemoryProvider = new ServiceCollection()
                .AddEntityFrameworkInMemoryDatabase()
                .BuildServiceProvider();

            SwapToInMemory<PlatformDbContext>(services, inMemoryProvider, _platformDbName);
            SwapToInMemory<PractitionerDbContext>(services, inMemoryProvider, _practitionerDbName);
            // #4375 — the fix reads the account's real name off StudentProfile (Relationships module).
            SwapToInMemory<RelationshipsDbContext>(services, inMemoryProvider, _relationshipsDbName);

            services.AddAuthentication(SeededUserAuthHandler.SchemeName)
                .AddScheme<Microsoft.AspNetCore.Authentication.AuthenticationSchemeOptions, SeededUserAuthHandler>(
                    SeededUserAuthHandler.SchemeName, _ => { });

            // Without this the request is challenged by the cookie scheme and bounced to /account/sign-in —
            // and the endpoint under test never runs at all.
            services.PostConfigure<Microsoft.AspNetCore.Authentication.AuthenticationOptions>(options =>
            {
                options.DefaultAuthenticateScheme = SeededUserAuthHandler.SchemeName;
                options.DefaultChallengeScheme = SeededUserAuthHandler.SchemeName;
                options.DefaultScheme = SeededUserAuthHandler.SchemeName;
            });
        });
    }

    private static void SwapToInMemory<TContext>(
        IServiceCollection services, IServiceProvider inMemoryProvider, string dbName)
        where TContext : DbContext
    {
        var descriptors = services
            .Where(d => d.ServiceType == typeof(TContext)
                        || (d.ServiceType.IsGenericType
                            && d.ServiceType.GetGenericArguments() is [var arg]
                            && arg == typeof(TContext)))
            .ToList();

        foreach (var descriptor in descriptors)
            services.Remove(descriptor);

        services.AddDbContext<TContext>(options =>
            options.UseInMemoryDatabase(dbName).UseInternalServiceProvider(inMemoryProvider));
    }
}
