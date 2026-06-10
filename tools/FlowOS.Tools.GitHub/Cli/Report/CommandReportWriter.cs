using System.Diagnostics;
using System.Text.Json;

namespace FlowOS.Tools.GitHub.Cli.Report;

internal sealed class CommandReportWriter
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
    };

    private readonly string? _outputPath;
    private readonly CommandReport _report;
    private readonly Stopwatch _sw = Stopwatch.StartNew();

    internal CommandReportWriter(string command, string? outputPath)
    {
        _outputPath = outputPath;
        _report = new CommandReport
        {
            Command = command,
            StartedAt = DateTimeOffset.UtcNow,
        };
    }

    internal void SetProcessed(int count) => _report.Processed = count;
    internal void AddWarning(string message, string? code = null, string? target = null)
    {
        _report.Warnings++;
        _report.Findings.Add(new ReportFinding { Severity = FindingSeverity.Warning, Code = code, Target = target, Message = message });
    }

    internal void AddError(string message, string? code = null, string? target = null)
    {
        _report.Errors++;
        _report.Findings.Add(new ReportFinding { Severity = FindingSeverity.Error, Code = code, Target = target, Message = message });
    }

    internal void AddInfo(string message, string? code = null, string? target = null) =>
        _report.Findings.Add(new ReportFinding { Severity = FindingSeverity.Info, Code = code, Target = target, Message = message });

    internal void AddArtifact(string path) => _report.OutputArtifacts.Add(path);

    internal async Task WriteAsync(int exitCode)
    {
        if (_outputPath is null)
            return;

        _report.DurationMs = _sw.ElapsedMilliseconds;
        _report.ExitCode = exitCode;

        var dir = Path.GetDirectoryName(_outputPath);
        if (!string.IsNullOrWhiteSpace(dir))
            Directory.CreateDirectory(dir);

        var json = JsonSerializer.Serialize(_report, JsonOptions);
        await File.WriteAllTextAsync(_outputPath, json).ConfigureAwait(false);
        try { Console.WriteLine($"Report: {_outputPath}"); }
        catch (ObjectDisposedException) { }
    }
}
