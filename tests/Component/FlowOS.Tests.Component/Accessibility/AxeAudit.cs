// SPDX-License-Identifier: Apache-2.0
using System.Diagnostics;
using System.Text;
using System.Text.Json;

namespace FlowOS.Tests.Component.Accessibility;

/// <summary>One node a rule failed on: the CSS target axe reports and the markup of the node.</summary>
public sealed record AxeNode(string Target, string Html);

/// <summary>One failed rule: its id (for example <c>button-name</c>), its impact and the nodes it failed on.</summary>
public sealed record AxeViolation(string Id, string? Impact, string Help, IReadOnlyList<AxeNode> Nodes);

public sealed record AxeResult(string AxeVersion, int RulesRun, IReadOnlyList<AxeViolation> Violations)
{
    /// <summary>What a failing test prints: every rule id with its nodes, so the reader can open the node and not the log of a browser.</summary>
    public string Describe() => string.Join(
        "\n",
        Violations.Select(v => $"{v.Id} ({v.Impact}) — {v.Help}\n" + string.Join("\n", v.Nodes.Select(n => $"    {n.Target}\n      {n.Html}"))));
}

/// <summary>
/// #7522 (D31-P1, DEC-289) — axe-core over the markup a component test rendered. The page is handed to a Node process (<c>axe-runner.js</c>: jsdom + the pinned axe-core of the repository's
/// <c>package.json</c>, WCAG 2 A/AA) and the violations come back as data; nothing is fetched at test time. A missing Node or a missing <c>npm ci</c> is an exception, never a pass: an audit that
/// could not run must not read as «0 violations».
/// </summary>
public static class AxeAudit
{
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(90);
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web);

    /// <summary>Wraps <paramref name="bodyHtml"/> in a document (<c>lang</c> and <c>data-theme</c> as the app sets them) and audits it.</summary>
    public static async Task<AxeResult> RunAsync(string bodyHtml, string theme = "light", string lang = "uk")
    {
        var document = $"<!doctype html><html lang=\"{lang}\" data-theme=\"{theme}\"><head><meta charset=\"utf-8\"><title>axe</title></head><body><main>{bodyHtml}</main></body></html>";
        var root = FindRepoRoot();
        if (!Directory.Exists(Path.Combine(root, "node_modules", "axe-core")) || !Directory.Exists(Path.Combine(root, "node_modules", "jsdom")))
            throw new InvalidOperationException("axe-core / jsdom are not installed — run `npm ci` in the repository root. This is the checkout, not the change: a fresh clone or worktree has no node_modules, and EVERY test that audits fails with this one message until it is there. The accessibility audit cannot run, which is not the same as passing it.");

        var start = new ProcessStartInfo("node", ["--no-warnings", Path.Combine(root, "tests", "Component", "FlowOS.Tests.Component", "Accessibility", "axe-runner.js")])
        {
            WorkingDirectory = root,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false),
        };

        using var process = Process.Start(start) ?? throw new InvalidOperationException("node could not be started — the accessibility audit needs Node.js on PATH (the lint toolchain already does).");
        var output = process.StandardOutput.ReadToEndAsync();
        var errors = process.StandardError.ReadToEndAsync();
        await process.StandardInput.WriteAsync(document);
        process.StandardInput.Close();

        using var cancel = new CancellationTokenSource(Timeout);
        try
        {
            await process.WaitForExitAsync(cancel.Token);
        }
        catch (OperationCanceledException)
        {
            // A runner that outlived its deadline must not outlive the test: it would hold the worker and the next run would start beside it.
            process.Kill(entireProcessTree: true);
            throw new TimeoutException($"axe-runner did not finish in {Timeout.TotalSeconds:0} s and was stopped — the audit did not run, which is not the same as passing it.");
        }

        if (process.ExitCode != 0)
            throw new InvalidOperationException($"axe-runner failed (exit {process.ExitCode}): {await errors}");

        var parsed = JsonSerializer.Deserialize<Payload>(await output, Json) ?? throw new InvalidOperationException("axe-runner printed nothing readable.");
        return new AxeResult(
            parsed.Axe,
            parsed.RulesRun,
            [.. parsed.Violations.Select(v => new AxeViolation(v.Id, v.Impact, v.Help, [.. v.Nodes.Select(n => new AxeNode(n.Target, n.Html))]))]);
    }

    private static string FindRepoRoot()
    {
        var dir = AppContext.BaseDirectory;
        while (dir is not null && !File.Exists(Path.Combine(dir, "FlowOS.sln")))
            dir = Path.GetDirectoryName(dir);

        return dir ?? throw new InvalidOperationException("Repository root (FlowOS.sln) not found above the test output.");
    }

    private sealed record Payload(string Axe, int RulesRun, List<PayloadViolation> Violations);

    private sealed record PayloadViolation(string Id, string? Impact, string Help, List<PayloadNode> Nodes);

    private sealed record PayloadNode(string Target, string Html);
}
