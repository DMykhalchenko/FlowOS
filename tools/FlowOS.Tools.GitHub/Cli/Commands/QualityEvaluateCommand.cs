using System.Text.Json;
using FlowOS.Tools.GitHub.Delivery.Models;
using FlowOS.Tools.GitHub.Drift.Models;
using FlowOS.Tools.GitHub.Operations;
using FlowOS.Tools.GitHub.Process;
using FlowOS.Tools.GitHub.Quality.Models;
using Microsoft.Extensions.DependencyInjection;

namespace FlowOS.Tools.GitHub.Cli.Commands;

internal static class QualityEvaluateCommand
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    public static async Task<int> ExecuteAsync(IServiceProvider provider, string[] args)
    {
        var driftPath     = CommandHelper.Resolve(args, "--drift", null);
        var readinessPath = CommandHelper.Resolve(args, "--release-readiness", null);
        var evidencePath  = CommandHelper.Resolve(args, "--pr-evidence", null);
        var outPath       = CommandHelper.Resolve(args, "--out", null);

        if (driftPath is null && readinessPath is null && evidencePath is null)
        {
            Console.Error.WriteLine("Provide at least one report input: --drift, --release-readiness, or --pr-evidence.");
            return 1;
        }

        var input = new QualityEvaluationInput
        {
            DriftReport           = await TryDeserializeAsync<FlowOSDriftReport>(driftPath),
            ReleaseReadinessReport = await TryDeserializeAsync<ReleaseReadinessReport>(readinessPath),
            PrEvidence            = await LoadPrEvidenceAsync(evidencePath),
            DriftReportPath       = driftPath,
            ReleaseReadinessPath  = readinessPath,
            PrEvidencePath        = evidencePath,
        };

        var operation = provider.GetRequiredService<EvaluateReleaseQualityOperation>();
        var result = operation.Execute(new EvaluateReleaseQualityCommand(input));

        if (result.IsFailure)
        {
            Console.Error.WriteLine("Quality evaluation failed: " + string.Join("; ", result.Errors));
            return 1;
        }

        var report = result.Value!;

        Console.WriteLine($"Quality verdict: {report.OverallVerdict}");
        Console.WriteLine();

        foreach (var gate in report.Gates)
        {
            var icon = gate.State == QualityGateState.Passed ? "✓"
                : gate.State == QualityGateState.Warning ? "⚠"
                : gate.State == QualityGateState.ManualVerificationRequired ? "?"
                : "✗";
            Console.WriteLine($"  {icon} {gate.Gate}: {gate.Description}");
        }

        if (report.Findings.Any(f => f.State == QualityGateState.Failed))
        {
            Console.WriteLine();
            Console.WriteLine("Failures:");
            foreach (var f in report.Findings.Where(x => x.State == QualityGateState.Failed))
                Console.WriteLine($"  [{f.Gate}/{f.Category}] {f.Detail}");
        }

        if (report.Findings.Any(f => f.State == QualityGateState.ManualVerificationRequired))
        {
            Console.WriteLine();
            Console.WriteLine("Manual verification required:");
            foreach (var f in report.Findings.Where(x => x.State == QualityGateState.ManualVerificationRequired))
                Console.WriteLine($"  [{f.Gate}/{f.Category}] {f.Detail}");
        }

        if (outPath is not null)
        {
            var outputDir = Path.GetDirectoryName(outPath);
            if (!string.IsNullOrWhiteSpace(outputDir))
                Directory.CreateDirectory(outputDir);

            await File.WriteAllTextAsync(outPath, JsonSerializer.Serialize(report, JsonOptions)).ConfigureAwait(false);
            Console.WriteLine($"Report written to: {outPath}");
        }

        return report.OverallVerdict == QualityGateState.Failed ? 1 : 0;
    }

    private static async Task<T?> TryDeserializeAsync<T>(string? path) where T : class
    {
        if (path is null) return null;
        if (!File.Exists(path))
        {
            Console.WriteLine($"[WARN] File not found: {path} — gate will be ManualVerificationRequired.");
            return null;
        }

        try
        {
            var json = await File.ReadAllTextAsync(path).ConfigureAwait(false);
            return JsonSerializer.Deserialize<T>(json, JsonOptions);
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[WARN] Failed to parse {path}: {ex.Message} — gate will be ManualVerificationRequired.");
            return null;
        }
    }

    private static async Task<PrEvidenceInput?> LoadPrEvidenceAsync(string? path)
    {
        if (path is null) return null;
        if (!File.Exists(path))
        {
            Console.WriteLine($"[WARN] File not found: {path} — PR evidence gate will be ManualVerificationRequired.");
            return null;
        }

        try
        {
            var json = await File.ReadAllTextAsync(path).ConfigureAwait(false);
            // PR evidence JSON has a nested ValidationResult with Applied/PendingConfirm/ManualOnly arrays
            using var doc = JsonDocument.Parse(json);
            var root = doc.RootElement;

            if (!root.TryGetProperty("validationResult", out var vr))
                return new PrEvidenceInput { IsClean = true };

            var pending = ExtractMessages(vr, "pendingConfirm");
            var manual  = ExtractMessages(vr, "manualOnly");

            return new PrEvidenceInput
            {
                IsClean = pending.Count == 0 && manual.Count == 0,
                PendingConfirmCount = pending.Count,
                ManualOnlyCount = manual.Count,
                PendingConfirmMessages = pending,
                ManualOnlyMessages = manual,
            };
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[WARN] Failed to parse PR evidence {path}: {ex.Message} — gate will be ManualVerificationRequired.");
            return null;
        }
    }

    private static IReadOnlyList<string> ExtractMessages(JsonElement parent, string arrayName)
    {
        if (!parent.TryGetProperty(arrayName, out var arr) || arr.ValueKind != JsonValueKind.Array)
            return Array.Empty<string>();

        return arr.EnumerateArray()
            .Select(el => el.TryGetProperty("message", out var msg) ? msg.GetString() ?? string.Empty : string.Empty)
            .Where(m => m.Length > 0)
            .ToArray();
    }
}
