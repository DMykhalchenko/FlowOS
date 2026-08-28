using System.Text.RegularExpressions;

namespace FlowOS.Tests.Architecture.Persistence;

/// <summary>
/// #4644 — a module's EF migration must not read or write another module's schema in raw SQL.
///
/// <para>Every other architecture guard in this project (module-boundary tests, <c>WebClientScopeIsolationGuardTests</c>,
/// <c>TenantScopeGlobalGuardTests</c>) inspects C# project references or reflected call sites. None of them see inside
/// a <c>migrationBuilder.Sql("""...""")</c> string — the compiler treats it as opaque text, so a migration can name
/// another module's schema in raw SQL and nothing catches it. That is exactly what shipped in
/// <c>PaymentClientIdKind</c> (#4638): a Payments migration read <c>crm.clients</c> to classify existing rows, which
/// also broke <c>PaymentWebhookEndpointTests</c> — a payments-only integration world with no <c>crm</c> schema to find
/// (#4644 moved that classification into a one-time Web task, the layer actually entitled to read two schemas).</para>
///
/// <para><b>Three crossings predate this guard and are grandfathered by name, not by pattern</b> — an unnamed
/// allowlist is how an invariant decays into a habit (AGENTS.md — Architecture Rules, tenancy exceptions). All three
/// are guarded at the SQL level with <c>to_regclass</c> so a database that migrates the owning module alone does not
/// fail, and each has a comment at the call site stating why the crossing is a one-time, deliberate data translation
/// rather than a standing dependency:</para>
/// <list type="bullet">
/// <item><c>Scheduling/20260712055550_AddRecurringScheduleDiscipline.cs</c> reads <c>booking.bookings</c> to decide
/// whether an untagged slot has bookings before backfilling its discipline.</item>
/// <item><c>Telegram/20260713192519_BindTelegramToActorNotClient.cs</c> reads <c>crm.clients</c> to translate a
/// binding's client id into the platform-actor id that client links to.</item>
/// <item><c>Platform/20260713220029_MergePractitionerFaceIntoThePerson.cs</c> reads
/// <c>practitioner.practitioner_profiles</c> to carry an avatar reference onto the merged person record.</item>
/// </list>
/// <para>A FOURTH migration would need its own line here, with its own reason — not a wider pattern exemption. That
/// is the point: the bar for crossing a module's schema in a migration should stay high enough that it is always a
/// deliberate, reviewed exception, never a default.</para>
/// </summary>
public sealed class MigrationSqlDoesNotCrossModuleSchemaGuardTests
{
    private static readonly string RepoRoot = FindRepoRoot();
    private static readonly string ModulesRoot = Path.Combine(RepoRoot, "src", "Modules");

    // (migration file path suffix, the foreign schema it is allowed to name, why).
    private static readonly (string FileSuffix, string ForeignSchema)[] GrandfatheredCrossings =
    [
        ("Scheduling/FlowOS.Modules.Scheduling.Infrastructure/Persistence/Migrations/20260712055550_AddRecurringScheduleDiscipline.cs", "booking"),
        ("Telegram/FlowOS.Modules.Telegram.Infrastructure/Persistence/Migrations/20260713192519_BindTelegramToActorNotClient.cs", "crm"),
        ("Platform/FlowOS.Modules.Platform.Infrastructure/Persistence/Migrations/20260713220029_MergePractitionerFaceIntoThePerson.cs", "practitioner"),
    ];

    [Fact]
    public void NoMigration_ReadsOrWritesAnotherModulesSchemaInRawSql_UnlessGrandfathered()
    {
        var schemasByModule = SchemasOwnedByEachModule();
        var allKnownSchemas = schemasByModule.Values.SelectMany(s => s).ToHashSet(StringComparer.Ordinal);

        var violations = new List<string>();

        foreach (var (module, ownSchemas) in schemasByModule)
        {
            foreach (var file in MigrationFiles(module))
            {
                var sql = string.Concat(ExtractSqlArguments(File.ReadAllText(file)));
                var foreignSchemas = SchemaTokens(sql)
                    .Where(allKnownSchemas.Contains)
                    .Where(schema => !ownSchemas.Contains(schema))
                    .Distinct(StringComparer.Ordinal)
                    .ToList();

                foreach (var foreign in foreignSchemas)
                {
                    var grandfathered = GrandfatheredCrossings.Any(g =>
                        file.Replace('\\', '/').EndsWith(g.FileSuffix, StringComparison.Ordinal) && g.ForeignSchema == foreign);

                    if (!grandfathered)
                        violations.Add($"{Path.GetFileName(file)} ({module}) references schema '{foreign}'");
                }
            }
        }

        Assert.True(
            violations.Count == 0,
            "These migrations read or write another module's schema in raw SQL, a crossing the architecture tests "
            + "that inspect project references cannot see (#4644): " + string.Join("; ", violations) + ". "
            + "Move the cross-module read into a one-time Web task instead (see ClientKindClassificationBackfillJob), "
            + "or add a named, reasoned entry to GrandfatheredCrossings if this is a genuine one-time data translation.");
    }

    // The control: prove the extractor and schema-token regex actually find a crossing, on text that never
    // touches disk. Without this, a scanner that silently matched nothing (a changed Sql() call shape, a
    // typo'd regex) would leave the assertion above vacuously green — the exact failure mode this guard exists
    // to avoid reintroducing at one remove (#3028's IDF lesson: an instrument must be shown it can say "found").
    [Fact]
    public void TheExtractor_FindsAForeignSchemaReference_InRawSqlText()
    {
        const string source = """"
            migrationBuilder.Sql("""
                UPDATE payments.orders o
                SET client_kind = 'CrmClient'
                WHERE EXISTS (SELECT 1 FROM crm.clients c WHERE c.id = o.client_id);
                """);
            """";

        var sql = string.Concat(ExtractSqlArguments(source));
        var tokens = SchemaTokens(sql).ToList();

        Assert.Contains("payments", tokens);
        Assert.Contains("crm", tokens);
    }

    // #4659 — a dot-namespaced STRING VALUE, quoted, is not a schema reference. PersonalDataRecord.Section
    // values are exactly this shape ('crm.client', 'booking.booking', #4629): a migration backfilling one
    // as a SQL literal must not be read as reaching into the schema the string happens to name.
    [Fact]
    public void ALiteralStringShapedLikeASchemaReference_IsNotFlagged()
    {
        const string source = """"
            migrationBuilder.Sql("""
                UPDATE outbox.personal_data_records
                SET section = 'crm.client'
                WHERE section = 'booking.booking';
                """);
            """";

        var sql = string.Concat(ExtractSqlArguments(source));
        var tokens = SchemaTokens(sql).ToList();

        Assert.DoesNotContain("crm", tokens);
        Assert.DoesNotContain("booking", tokens);
        // The real, unquoted table this statement touches is still visible — stripping literals must not
        // blind the scan to genuine references sitting right next to them.
        Assert.Contains("outbox", tokens);
    }

    // And the grandfathered crossings must be REAL — each file must still name the schema its entry claims,
    // or the entry is silently exempting nothing (a renamed/removed migration) while looking like coverage.
    [Fact]
    public void EveryGrandfatheredCrossing_StillReferencesItsClaimedForeignSchema()
    {
        foreach (var (fileSuffix, foreignSchema) in GrandfatheredCrossings)
        {
            var path = Path.Combine(ModulesRoot, fileSuffix.Replace('/', Path.DirectorySeparatorChar));
            Assert.True(File.Exists(path), $"Grandfathered migration not found: {fileSuffix}");

            var sql = string.Concat(ExtractSqlArguments(File.ReadAllText(path)));
            Assert.Contains(foreignSchema, SchemaTokens(sql));
        }
    }

    // Every schema literal that appears anywhere in a module's OWN migrations — CreateTable, AddColumn,
    // Sql(...), all of it. That is the module's declared identity: the set of schemas it is allowed to touch
    // without needing a grandfathered entry.
    private static Dictionary<string, HashSet<string>> SchemasOwnedByEachModule()
    {
        var result = new Dictionary<string, HashSet<string>>(StringComparer.Ordinal);

        foreach (var moduleDir in Directory.GetDirectories(ModulesRoot))
        {
            var module = Path.GetFileName(moduleDir);
            var schemas = new HashSet<string>(StringComparer.Ordinal);

            foreach (var file in MigrationFiles(module))
            {
                foreach (Match m in Regex.Matches(File.ReadAllText(file), @"schema:\s*""([a-z_][a-z0-9_]*)"""))
                    schemas.Add(m.Groups[1].Value);
            }

            if (schemas.Count > 0)
                result[module] = schemas;
        }

        return result;
    }

    private static IEnumerable<string> MigrationFiles(string module)
    {
        var moduleDir = Path.Combine(ModulesRoot, module);
        if (!Directory.Exists(moduleDir))
            yield break;

        foreach (var file in Directory.EnumerateFiles(moduleDir, "*.cs", SearchOption.AllDirectories))
        {
            if (!file.Replace('\\', '/').Contains("/Migrations/", StringComparison.Ordinal))
                continue;

            var name = Path.GetFileName(file);
            if (name.EndsWith(".Designer.cs", StringComparison.Ordinal) || name.EndsWith("ModelSnapshot.cs", StringComparison.Ordinal))
                continue;

            yield return file;
        }
    }

    // The text argument(s) passed to migrationBuilder.Sql(...) -- both the triple-quoted raw-string shape this
    // codebase uses for multi-line SQL and the plain single-line string shape. Anything else EF's Migration API
    // does (AddColumn, CreateIndex, ...) is already visible to ordinary reflection-based guards and is out of
    // scope here on purpose: this test exists for the one shape those guards cannot see.
    private static IEnumerable<string> ExtractSqlArguments(string source)
    {
        foreach (Match m in Regex.Matches(source, @"\.Sql\(\s*""""""(.*?)""""""", RegexOptions.Singleline))
            yield return m.Groups[1].Value;

        foreach (Match m in Regex.Matches(source, @"\.Sql\(\s*""((?:[^""\\]|\\.)*)""\s*\)", RegexOptions.Singleline))
            yield return m.Groups[1].Value;
    }

    // schema.identifier references inside SQL text. An alias like `o.client_id` matches the same shape but is
    // filtered out by the caller comparing against the KNOWN schema set -- a one- or two-letter table alias is
    // never going to collide with a real schema name (crm, payments, booking, ...), and this test's own control
    // (TheExtractor_FindsAForeignSchemaReference_InRawSqlText) proves the positive case still fires.
    //
    // #4659 -- string literals are stripped FIRST. PersonalDataRecord.Section values are dot-namespaced
    // strings shaped exactly like a schema reference ('crm.client', 'booking.booking', #4629), and a
    // migration backfilling one of those as a SQL string constant (`SET section = 'crm.client'`) is not a
    // cross-schema read -- it is a value, quoted. Without this the first migration to write such a
    // literal fails the guard for a violation that was never there (caught in review on #4658, before it
    // could happen).
    private static IEnumerable<string> SchemaTokens(string sql) =>
        Regex.Matches(StripSqlStringLiterals(sql), @"\b([a-z_][a-z0-9_]*)\.[a-z_][a-z0-9_]*\b")
            .Select(m => m.Groups[1].Value);

    // SQL string literals are single-quoted, and a literal quote inside one is escaped by doubling it
    // ('it''s here'). Replacing each whole literal with an empty pair of quotes removes its content from
    // the schema-token scan while leaving the surrounding SQL (and its line/character positions for any
    // future diagnostics) otherwise intact.
    private static string StripSqlStringLiterals(string sql) =>
        Regex.Replace(sql, @"'(?:[^']|'')*'", "''");

    private static string FindRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null && !File.Exists(Path.Combine(dir.FullName, "FlowOS.sln")))
            dir = dir.Parent;
        return dir?.FullName ?? throw new InvalidOperationException("FlowOS.sln not found above the test assembly.");
    }
}
