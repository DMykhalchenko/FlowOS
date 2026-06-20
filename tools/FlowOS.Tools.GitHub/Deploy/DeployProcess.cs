using System.Diagnostics;
using SysProcess = System.Diagnostics.Process;

namespace FlowOS.Tools.GitHub.Deploy;

/// <summary>
/// Shared, forwarding process runner for the deploy command surface — streams the child's stdout/stderr
/// straight to the console and returns its exit code (1 if it cannot start). Used by both the deploy-run
/// and compose-lifecycle (down/reset) operations so the shell-out behaviour lives in one place.
/// </summary>
internal static class DeployProcess
{
    public static int RunForward(string file, IReadOnlyList<string> args, IReadOnlyDictionary<string, string>? env = null)
    {
        var psi = new ProcessStartInfo(file)
        {
            UseShellExecute = false,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var a in args)
            psi.ArgumentList.Add(a);
        if (env is not null)
        {
            foreach (var (k, v) in env)
                psi.Environment[k] = v;
        }

        try
        {
            using var proc = SysProcess.Start(psi);
            if (proc is null)
                return 1;

            // Stream stdout and stderr line-by-line so the caller sees progress in real time.
            proc.OutputDataReceived += (_, e) => { if (e.Data is not null) Console.WriteLine(e.Data); };
            proc.ErrorDataReceived  += (_, e) => { if (e.Data is not null) Console.Error.WriteLine(e.Data); };
            proc.BeginOutputReadLine();
            proc.BeginErrorReadLine();

            proc.WaitForExit();
            return proc.ExitCode;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"command failed to start: {ex.Message}");
            return 1;
        }
    }

    /// <summary>
    /// Runs <paramref name="file"/> and captures its stdout (stderr still streams to the console).
    /// Returns the exit code and captured stdout (empty if the process cannot start). For short,
    /// scriptable queries such as <c>podman image inspect --format</c> — not for long streaming output.
    /// </summary>
    public static (int ExitCode, string StdOut) RunCapture(string file, IReadOnlyList<string> args)
    {
        var psi = new ProcessStartInfo(file) { UseShellExecute = false, RedirectStandardOutput = true };
        foreach (var a in args)
            psi.ArgumentList.Add(a);

        try
        {
            using var proc = SysProcess.Start(psi);
            if (proc is null)
                return (1, string.Empty);
            var stdout = proc.StandardOutput.ReadToEnd();
            proc.WaitForExit();
            return (proc.ExitCode, stdout);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"command failed to start: {ex.Message}");
            return (1, string.Empty);
        }
    }
}
