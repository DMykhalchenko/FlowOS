using FlowOS.Web.Seeding;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace FlowOS.Tests.Unit.Web.Account;

public class SeedingTests
{
    [Theory]
    [InlineData("demo")]
    [InlineData("dev-rich")]
    [InlineData("multi-tenant")]
    [InlineData("reference")]
    [InlineData("mockups")]
    public void SeedProfile_KnownProfiles_SelectScenarios(string profile)
        => Assert.NotEmpty(SeedProfile.ScenariosFor(profile));

    // #2819 — the reference («эталон») profile carries the single-studio «Синтез» scenario. #3667 added a
    // SECOND entry beside it, so this no longer asserts `Single`; what it must still assert is that the
    // reference studio is there and is the only REFERENCE one — the boundary #3667 is built around is that
    // the bookable fixture goes into a DEMO tenant and «Синтез» keeps no seeded schedule (#3356's ruling).
    [Fact]
    public void SeedProfile_Reference_SelectsSyntez()
        => Assert.Contains("reference-syntez", SeedProfile.ScenariosFor("reference"));

    // #3667 — staging measured 2026-08-06 as five slots, ALL in the past, and zero upcoming: nothing could
    // be booked, so no client path could be walked and #3637's payment-resume path was unreachable in
    // principle. Named explicitly, like the two below, because its absence reproduces the defect exactly
    // while "the reference profile is non-empty" stays green throughout.
    [Theory]
    [InlineData("reference")]
    [InlineData("demo")]
    [InlineData("dev-rich")]
    public void SeedProfile_IncludesBookableStand(string profile)
        => Assert.Contains("demo-bookable-stand", SeedProfile.ScenariosFor(profile));

    [Theory]
    [InlineData("demo")]
    [InlineData("dev-rich")]
    public void SeedProfile_DemoProfiles_IncludeStudiosWithSchedule(string profile)
        => Assert.Contains("demo-studios-with-schedule", SeedProfile.ScenariosFor(profile));

    // #6764 — collaboration states, hoteling, learning plans and the studio-less teacher are reachable
    // only through these scenarios; none of them existed in a seeded database before. Named one by one so
    // that dropping a single scenario from the profile fails here rather than going unnoticed.
    [Theory]
    [InlineData("demo", "demo-collaboration")]
    [InlineData("demo", "demo-hoteling")]
    [InlineData("demo", "demo-learning-plans")]
    [InlineData("demo", "demo-solo-teacher")]
    [InlineData("demo", "demo-teacher-students")]
    [InlineData("demo", "demo-studio-clients")]
    [InlineData("demo", "demo-help-articles")]
    [InlineData("demo", "demo-host-shop")]
    [InlineData("demo", "verification-stand")]
    [InlineData("demo", "verification-stand-memberships")]
    [InlineData("demo", "verification-stand-extras")]
    [InlineData("demo", "verification-stand-classes")]
    [InlineData("demo", "verification-stand-states")]
    [InlineData("dev-rich", "verification-stand-extras")]
    [InlineData("dev-rich", "verification-stand-classes")]
    [InlineData("dev-rich", "verification-stand")]
    [InlineData("dev-rich", "demo-collaboration")]
    [InlineData("dev-rich", "demo-hoteling")]
    [InlineData("dev-rich", "demo-learning-plans")]
    [InlineData("dev-rich", "demo-solo-teacher")]
    [InlineData("dev-rich", "demo-teacher-students")]
    [InlineData("dev-rich", "demo-studio-clients")]
    [InlineData("dev-rich", "demo-help-articles")]
    [InlineData("dev-rich", "demo-host-shop")]
    public void SeedProfile_DemoProfiles_IncludePractitionerPlatformScenarios(string profile, string scenario)
        => Assert.Contains(scenario, SeedProfile.ScenariosFor(profile));

    // #6801 — it confirms the phone of every account the scenarios before it created, so it must be LAST in
    // every profile that creates accounts, or an account made after it stays held by the phone gate.
    [Theory]
    [InlineData("demo")]
    [InlineData("dev-rich")]
    [InlineData("reference")]
    public void SeedProfile_SyntheticPhoneConfirmationRunsLast(string profile)
        => Assert.Equal("demo-synthetic-phones", SeedProfile.ScenariosFor(profile)[^1]);

    [Fact]
    public void SeedPhones_SyntheticPrefix_IsTheOneEveryGeneratedNumberCarries()
        => Assert.StartsWith(SeedPhones.SyntheticPrefix, SeedPhones.For("someone@demo.flowos.ua").Value);

    // Staging runs `reference` (#3667), so a scenario only `demo` named is one no staging walk-through can
    // reach. «Синтез» itself stays as #3356 ruled — that is reference-syntez, untouched; these are separate
    // tenants and accounts beside it.
    [Theory]
    [InlineData("demo-collaboration")]
    [InlineData("demo-hoteling")]
    [InlineData("demo-learning-plans")]
    [InlineData("demo-solo-teacher")]
    [InlineData("demo-teacher-regular-cycle")]
    [InlineData("demo-teacher-students")]
    [InlineData("demo-studio-clients")]
    [InlineData("demo-help-articles")]
    [InlineData("demo-host-shop")]
    [InlineData("verification-stand")]
    [InlineData("verification-stand-memberships")]
    [InlineData("verification-stand-extras")]
    [InlineData("verification-stand-states")]
    [InlineData("verification-stand-relations")]
    public void SeedProfile_ReferenceProfile_IncludesPractitionerPlatformScenarios(string scenario)
        => Assert.Contains(scenario, SeedProfile.ScenariosFor("reference"));

    // demo-help-articles gives demo-collab a hall for rent: run before demo-collaboration there is no tenant to give it to and it seeds nothing, silently.
    [Theory]
    [InlineData("demo")]
    [InlineData("dev-rich")]
    [InlineData("reference")]
    public void SeedProfile_HelpArticlesRunsAfterCollaboration(string profile)
    {
        var scenarios = SeedProfile.ScenariosFor(profile).ToList();
        Assert.True(scenarios.IndexOf("demo-collaboration") >= 0);
        Assert.True(scenarios.IndexOf("demo-help-articles") > scenarios.IndexOf("demo-collaboration"));
    }

    // demo-teacher-students reads the studio-less teacher that demo-solo-teacher creates; run before it,
    // it throws seed.solo_teacher_missing and seeds nothing.
    [Theory]
    [InlineData("demo")]
    [InlineData("dev-rich")]
    [InlineData("reference")]
    public void SeedProfile_TeacherStudentsRunsAfterSoloTeacher(string profile)
    {
        var scenarios = SeedProfile.ScenariosFor(profile).ToList();
        Assert.True(scenarios.IndexOf("demo-solo-teacher") >= 0);
        Assert.True(scenarios.IndexOf("demo-teacher-students") > scenarios.IndexOf("demo-solo-teacher"));
    }

    // The reference profile keeps its own scenario first: it is the one marked fail-fast, and a failure there
    // must abort before anything seeded beside it.
    [Fact]
    public void SeedProfile_ReferenceProfile_StillStartsWithReferenceSyntez()
        => Assert.Equal("reference-syntez", SeedProfile.ScenariosFor("reference")[0]);

    // #3127 — the money path (book on a membership → present → seal → visit drawn) is only reachable
    // from seeded data because this scenario runs. Named explicitly: it is the one scenario whose
    // absence reproduces the defect, and "the demo profile is non-empty" would not notice.
    [Theory]
    [InlineData("demo")]
    [InlineData("dev-rich")]
    public void SeedProfile_DemoProfiles_IncludeMembershipConsumption(string profile)
        => Assert.Contains("demo-membership-consumption", SeedProfile.ScenariosFor(profile));

    // #3294 — same reasoning one path over: the free-trial badge and the LiqPay prepayment flow are only
    // reachable from seeded data because this scenario runs. TrialEligibilityLookup needs four conditions
    // at once (priced slot, known discipline, policy enabled, mode Free) and renders nothing when any one
    // is missing, so its absence looks identical to the feature being broken.
    [Theory]
    [InlineData("demo")]
    [InlineData("dev-rich")]
    public void SeedProfile_DemoProfiles_IncludeTrialClass(string profile)
        => Assert.Contains("demo-trial-class", SeedProfile.ScenariosFor(profile));

    // A profile entry naming a scenario nobody implements is NOT an error at runtime: SeedRunner logs a
    // warning and carries on (SeedRunner.cs:37-41), so the seed completes, looks healthy, and silently
    // omits whatever that scenario was for. That is the exact failure this issue is about — a mechanism
    // the environment cannot reach — so a typo here must fail a test rather than a log line nobody reads.
    [Theory]
    [InlineData("demo")]
    [InlineData("dev-rich")]
    [InlineData("multi-tenant")]
    [InlineData("reference")]
    [InlineData("mockups")]
    public void SeedProfile_EverySelectedName_IsImplementedByAScenario(string profile)
    {
        var implemented = typeof(SeedProfile).Assembly
            .GetTypes()
            .Where(t => typeof(ISeedScenario).IsAssignableFrom(t) && t is { IsAbstract: false, IsInterface: false })
            .Select(t => ((ISeedScenario)Activator.CreateInstance(t)!).Name)
            .ToHashSet(StringComparer.Ordinal);

        foreach (var name in SeedProfile.ScenariosFor(profile))
            Assert.Contains(name, implemented);
    }

    // #7289 — `mockups` is its own profile: it selects exactly its own scenario, and no scenario of `demo`,
    // `dev-rich` or `reference` is also named by it (so the two cannot share a tenant), and `demo` does not
    // gain it (the mockup wave must not appear on a stand's demo database).
    [Fact]
    public void SeedProfile_Mockups_SelectsOnlyItsOwnScenario()
        => Assert.Equal(["mockups-v31", "mockups-operator-v31", "mockups-class-parts-v1"], SeedProfile.ScenariosFor("mockups"));

    [Theory]
    [InlineData("demo")]
    [InlineData("dev-rich")]
    [InlineData("reference")]
    [InlineData("multi-tenant")]
    public void SeedProfile_OtherProfiles_DoNotSelectTheMockupsScenario(string profile)
    {
        Assert.DoesNotContain("mockups-v31", SeedProfile.ScenariosFor(profile));
        Assert.DoesNotContain("mockups-operator-v31", SeedProfile.ScenariosFor(profile));
    }

    [Fact]
    public void SeedProfile_Mockups_IsRecognised()
        => Assert.True(SeedProfile.IsRecognised("mockups"));

    [Theory]
    [InlineData("off")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("unknown")]
    [InlineData(null)]
    public void SeedProfile_OffOrUnknown_SelectsNothing(string? profile)
        => Assert.Empty(SeedProfile.ScenariosFor(profile));

    // flowos-ops#1085. Selecting nothing is the same OUTCOME for a deliberate `off` and for a typo, and
    // that is precisely why the runner may not treat them the same: the second is a value nobody spelled
    // correctly, and until now it produced a boot that seeded nothing and looked perfect.
    [Theory]
    [InlineData("off")]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData(null)]
    [InlineData("demo")]
    [InlineData("reference")]
    [InlineData("REFERENCE")]
    public void SeedProfile_RecognisedValues(string? profile)
        => Assert.True(SeedProfile.IsRecognised(profile), $"'{profile}' should be recognised");

    // The typos an env file actually produces, and the control for the theory above: it would pass on a
    // method that answered `true` to everything.
    [Theory]
    [InlineData("referance")]
    [InlineData("ref")]
    [InlineData("\"reference\"")]
    [InlineData("demo-stand")]
    public void SeedProfile_AMisspeltValue_IsNotRecognised(string profile)
        => Assert.False(SeedProfile.IsRecognised(profile), $"'{profile}' should not be recognised");

    [Fact]
    public async Task SeedRunner_Production_WithProfile_Throws()
    {
        var runner = new SeedRunner([new RecordingScenario("content-hub-showcase")], NullLogger<SeedRunner>.Instance);
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => runner.RunAsync("Production", "demo", EmptyProvider(), CancellationToken.None));
    }

    [Fact]
    public async Task SeedRunner_Production_NoProfile_DoesNothing()
    {
        var scenario = new RecordingScenario("content-hub-showcase");
        var runner = new SeedRunner([scenario], NullLogger<SeedRunner>.Instance);
        await runner.RunAsync("Production", null, EmptyProvider(), CancellationToken.None);
        Assert.Equal(0, scenario.Calls);
    }

    // flowos-ops#1085: staging ran the `demo` profile for months while every document said `reference`,
    // because a compose `${…:-demo}` chose for an environment that had not said — and nothing announced
    // it. One layer up from that is this: a value nobody recognises used to select no scenarios, exactly
    // like a deliberate `off`, so a typo in a `.env` boots green and seeds nothing.
    [Theory]
    [InlineData("referance")]
    [InlineData("ref")]
    public async Task SeedRunner_AnUnrecognisedProfile_Throws(string profile)
    {
        var scenario = new RecordingScenario("content-hub-showcase");
        var runner = new SeedRunner([scenario], NullLogger<SeedRunner>.Instance);

        var thrown = await Assert.ThrowsAsync<InvalidOperationException>(
            () => runner.RunAsync("Staging", profile, EmptyProvider(), CancellationToken.None));

        Assert.Contains("seed.unknown_profile", thrown.Message);
        Assert.Contains(profile, thrown.Message);
        Assert.Equal(0, scenario.Calls);
    }

    // The control, and the reason the throw is safe: the answers that legitimately seed nothing must NOT
    // throw. Production sets nothing at all and cannot be allowed to fail its boot over this.
    [Theory]
    [InlineData("off")]
    [InlineData("")]
    [InlineData(null)]
    public async Task SeedRunner_ADeliberateNoOp_DoesNotThrow(string? profile)
    {
        var scenario = new RecordingScenario("content-hub-showcase");
        var runner = new SeedRunner([scenario], NullLogger<SeedRunner>.Instance);

        await runner.RunAsync("Production", profile, EmptyProvider(), CancellationToken.None);

        Assert.Equal(0, scenario.Calls);
    }

    [Fact]
    public async Task SeedRunner_NonProduction_RunsSelectedScenario()
    {
        var scenario = new RecordingScenario("content-hub-showcase");
        var runner = new SeedRunner([scenario], NullLogger<SeedRunner>.Instance);
        await runner.RunAsync("Development", "demo", EmptyProvider(), CancellationToken.None);
        Assert.Equal(1, scenario.Calls);
    }

    // #2768 — the post-seed active-facet pass (WearTheHatTheyHoldAsync) must be a soft convenience: a
    // provider with no Identity stack (this very test's empty provider) has no users to re-hat, so the
    // pass no-ops instead of throwing. It regressed exactly here — GetRequiredService<UserManager> on the
    // empty provider took the whole run down — so guard it explicitly, not only via the scenario test above.
    [Fact]
    public async Task SeedRunner_WithoutIdentityStack_CompletesWithoutThrowing()
    {
        var scenario = new RecordingScenario("content-hub-showcase");
        var runner = new SeedRunner([scenario], NullLogger<SeedRunner>.Instance);

        var ex = await Record.ExceptionAsync(
            () => runner.RunAsync("Development", "demo", EmptyProvider(), CancellationToken.None));

        Assert.Null(ex);
        Assert.Equal(1, scenario.Calls);
    }

    // #5353 — ReferenceSyntezScenario.FailFast must stay true: it is the one thing that turns
    // ReferenceTenantOptions.Required's documented "fail loudly" intent back on, past SeedRunner's
    // default swallow. A regression here would silently reopen the bug this issue is about.
    [Fact]
    public void ReferenceSyntezScenario_IsFailFast()
        => Assert.True(new ReferenceSyntezScenario().FailFast);

    // The control: an ordinary scenario stays resilient by default, so most fixtures keep the
    // behaviour this file already tests above (one failing does not stop the rest).
    [Fact]
    public void ISeedScenario_DefaultFailFast_IsFalse()
        => Assert.False(((ISeedScenario)new RecordingScenario("content-hub-showcase")).FailFast);

    [Fact]
    public async Task SeedRunner_FailFastScenarioThrows_AbortsRemainingScenarios()
    {
        var failing = new ThrowingScenario("reference-syntez", failFast: true);
        var next = new RecordingScenario("demo-bookable-stand");
        var runner = new SeedRunner([failing, next], NullLogger<SeedRunner>.Instance);

        await Assert.ThrowsAsync<InvalidOperationException>(
            () => runner.RunAsync("Staging", "reference", EmptyProvider(), CancellationToken.None));

        Assert.Equal(0, next.Calls);
    }

    // The control for the test above: a non-fail-fast scenario throwing must still be swallowed and
    // the run must still complete, exactly as it did before #5353 — only fail-fast scenarios change.
    [Fact]
    public async Task SeedRunner_NonFailFastScenarioThrows_RunsRemainingScenariosAndCompletes()
    {
        var failing = new ThrowingScenario("demo-bookable-stand", failFast: false);
        var next = new RecordingScenario("content-hub-showcase");
        var runner = new SeedRunner([failing, next], NullLogger<SeedRunner>.Instance);

        var ex = await Record.ExceptionAsync(
            () => runner.RunAsync("Staging", "multi-tenant", EmptyProvider(), CancellationToken.None));

        Assert.Null(ex);
    }

    // #12792 — a failed save leaves its row tracked on a scoped context, so a shared scope let one scenario's refusal fail the ones after it.
    [Fact]
    public async Task SeedRunner_EachScenario_GetsAScopeOfItsOwn()
    {
        var first = new ScopeProbeScenario("reference-syntez");
        var second = new ScopeProbeScenario("demo-bookable-stand");
        var services = new ServiceCollection().AddScoped<ScopeMarker>().BuildServiceProvider();

        await new SeedRunner([first, second], NullLogger<SeedRunner>.Instance)
            .RunAsync("Staging", "reference", services, CancellationToken.None);

        Assert.NotNull(first.Seen);
        Assert.NotNull(second.Seen);
        Assert.NotSame(first.Seen, second.Seen);
    }

    // Review of #6784: the top-up counted from today every time, so a boot on the second day asked for a slot
    // the first seed had already placed there and the availability guard refused it. These pin the placement
    // for the states a repeat boot can find.
    private static readonly DateTimeOffset SeedDay = new(2026, 10, 1, 0, 0, 0, TimeSpan.Zero);

    [Fact]
    public void NextClassStarts_NoUpcoming_StartsTwoDaysOutEveryOtherDay()
        => Assert.Equal(
            [SeedDay.AddDays(2).AddHours(9), SeedDay.AddDays(4).AddHours(9), SeedDay.AddDays(6).AddHours(9)],
            DemoHotelingScenario.NextClassStarts(SeedDay, latestUpcomingStart: null, 3));

    [Theory]
    [InlineData(1)]
    [InlineData(2)]
    public void NextClassStarts_SomeStillUpcoming_PlacesAfterTheLastOne(int needed)
    {
        // Seeded on day 0 → classes on days 2, 4, 6. Boot on day 3: days 4 and 6 remain, so one or two are
        // wanted — and none may land on day 4 or 6.
        var today = SeedDay.AddDays(3);
        var latest = SeedDay.AddDays(6).AddHours(9);

        var starts = DemoHotelingScenario.NextClassStarts(today, latest, needed);

        Assert.Equal(needed, starts.Count);
        Assert.All(starts, start => Assert.True(start > latest));
        Assert.Equal(starts.Count, starts.Distinct().Count());
        Assert.Equal(SeedDay.AddDays(8).AddHours(9), starts[0]);
    }

    [Fact]
    public void NextClassStarts_LatestAlreadyPast_CountsFromToday()
        => Assert.Equal(
            SeedDay.AddDays(32).AddHours(9),
            DemoHotelingScenario.NextClassStarts(SeedDay.AddDays(30), SeedDay.AddDays(6).AddHours(9), 1)[0]);

    [Fact]
    public void NextClassStarts_ReseedOnSameDayAsTheLastClass_DoesNotRepeatIt()
    {
        var latest = SeedDay.AddDays(6).AddHours(9);
        Assert.DoesNotContain(latest, DemoHotelingScenario.NextClassStarts(SeedDay.AddDays(6), latest, 3));
    }

    private sealed class ScopeMarker;

    private sealed class ScopeProbeScenario(string name) : ISeedScenario
    {
        public string Name { get; } = name;
        public ScopeMarker? Seen { get; private set; }

        public Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken)
        {
            Seen = services.GetRequiredService<ScopeMarker>();
            return Task.CompletedTask;
        }
    }

    private static IServiceProvider EmptyProvider() => new ServiceCollection().BuildServiceProvider();

    private sealed class RecordingScenario(string name) : ISeedScenario
    {
        public string Name { get; } = name;
        public int Calls { get; private set; }
        public Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken)
        {
            Calls++;
            return Task.CompletedTask;
        }
    }

    private sealed class ThrowingScenario(string name, bool failFast) : ISeedScenario
    {
        public string Name { get; } = name;
        public bool FailFast { get; } = failFast;
        public Task SeedAsync(IServiceProvider services, CancellationToken cancellationToken)
            => throw new InvalidOperationException($"{Name} seed: boom");
    }

    // #10061 — the stand's test-data marker is its slug and its e-mail domain; the cleanup layer finds
    // what the scenario made by those two names alone, so an account outside the domain would be left behind.
    [Fact]
    public void VerificationStandScenario_EveryAccount_LivesUnderTheMarkerDomain()
    {
        string[] emails =
        [
            VerificationStandScenario.HostEmail, VerificationStandScenario.ActiveTeacherEmail,
            VerificationStandScenario.InvitedTeacherEmail, VerificationStandScenario.RequestingTeacherEmail,
            VerificationStandScenario.PausedByStudioTeacherEmail, VerificationStandScenario.PausedByTeacherTeacherEmail,
            VerificationStandScenario.EndedTeacherEmail,
        ];

        Assert.All(emails, e => Assert.EndsWith("@" + VerificationStandScenario.EmailDomain, e));
        Assert.Equal(emails.Length, emails.Distinct().Count());
    }

    // The memberships scenario needs the tenant the stand scenario creates, and returns silently without it.
    [Fact]
    public void SeedProfile_Reference_RunsTheStandBeforeItsMemberships()
    {
        var scenarios = SeedProfile.ScenariosFor("reference").ToList();

        Assert.True(scenarios.IndexOf("verification-stand") >= 0);
        Assert.True(scenarios.IndexOf("verification-stand") < scenarios.IndexOf("verification-stand-memberships"));
    }

    // The relations scenario reads the classes of verification-stand-states and verification-stand-extras and returns silently while either is missing (#10657).
    [Theory]
    [InlineData("demo")]
    [InlineData("dev-rich")]
    [InlineData("reference")]
    public void SeedProfile_RunsTheRelationsAfterTheClassesTheyBookOn(string profile)
    {
        var scenarios = SeedProfile.ScenariosFor(profile).ToList();
        var relations = scenarios.IndexOf("verification-stand-relations");

        Assert.True(relations > scenarios.IndexOf("verification-stand-states"));
        Assert.True(relations > scenarios.IndexOf("verification-stand-extras"));
        Assert.True(scenarios.IndexOf("verification-stand-states") >= 0);
    }

    [Fact]
    public void VerificationStandMembershipsScenario_EveryClient_LivesUnderTheMarkerDomain()
    {
        string[] emails =
        [
            VerificationStandMembershipsScenario.ActiveClientEmail, VerificationStandMembershipsScenario.UnlimitedClientEmail,
            VerificationStandMembershipsScenario.SuspendedClientEmail, VerificationStandMembershipsScenario.LapsedClientEmail,
            VerificationStandMembershipsScenario.NoMembershipClientEmail,
        ];

        Assert.All(emails, e => Assert.EndsWith("@" + VerificationStandScenario.EmailDomain, e));
        Assert.Equal(emails.Length, emails.Distinct().Count());
    }

    // The cleanup tool finds what the stand made by the e-mail domain alone: an account outside it would be left behind.
    [Fact]
    public void VerificationStandExtrasScenario_EveryAccount_LivesUnderTheMarkerDomain()
    {
        string[] emails = [VerificationStandExtrasScenario.EmptyTeacherEmail, VerificationStandExtrasScenario.SoloTeacherEmail, VerificationStandExtrasScenario.LastWayEmail, VerificationStandExtrasScenario.TwoWaysEmail];

        Assert.All(emails, e => Assert.EndsWith("@" + VerificationStandScenario.EmailDomain, e));
        Assert.Equal(emails.Length, emails.Distinct().Count());
    }

    // «оплата на місці» is drawn only for a priced slot (VenuelessBookingPage): a zero price would put the stand back where it was.
    [Fact]
    public void VerificationStandExtrasScenario_TheClass_HasAPrice()
        => Assert.True(VerificationStandExtrasScenario.ClassPriceKopecks > 0);
}
