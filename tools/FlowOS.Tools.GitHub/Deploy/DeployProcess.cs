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
        var psi = new ProcessStartInfo(file) { UseShellExecute = false };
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
            proc.WaitForExit();
            return proc.ExitCode;
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"command failed to start: {ex.Message}");
            return 1;
        }
    }
}
