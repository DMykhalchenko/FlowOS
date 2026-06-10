using FlowOS.Tools.GitHub.Config;
using FlowOS.Tools.GitHub.Deploy;
using Microsoft.Extensions.Logging;
using SysProcess = System.Diagnostics.Process;
using SysProcessStartInfo = System.Diagnostics.ProcessStartInfo;

namespace FlowOS.Tools.GitHub.Daemon;

/// <summary>
/// Runs `ci test` in the published tool image (same path as `work finish`), tracking the process so
/// the daemon never starts a second run while one is in flight — concurrent containerized test runs
/// caused the resource-contention flakiness fixed under #915/#918.
/// </summary>
internal sealed class ContainerCiCheckRunner(FlowOSGitHubConfig config, ILogger<ContainerCiCheckRunner> logger) : ICiCheckRunner
{
    private SysProcess? _process;

    public bool IsRunning => _process is { HasExited: false };

    public void Start(int prNumber)
    {
        var repoRoot = Directory.GetCurrentDirectory();
        var psi = new SysProcessStartInfo("podman")
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            WorkingDirectory = repoRoot,
        };

        psi.ArgumentList.Add("run");
        psi.ArgumentList.Add("--rm");
        psi.ArgumentList.Add("--pull=newer");
        psi.ArgumentList.Add("--volume"); psi.ArgumentList.Add($"{repoRoot}:/src:ro");
        psi.ArgumentList.Add("--workdir"); psi.ArgumentList.Add("/src");
        foreach (var envVar in new[] { "GITHUB_TOKEN", "GH_TOKEN", "FLOWOS_GITHUB_TOKEN", "FLOWOS_GITHUB_PAT" })
            psi.ArgumentList.Add($"--env={envVar}");
        psi.ArgumentList.Add("--env=FLOWOS_IN_CONTAINER=1");
        psi.ArgumentList.Add(GhcrToolImage.Latest);
        psi.ArgumentList.Add("ci"); psi.ArgumentList.Add("test");
        psi.ArgumentList.Add("--pr"); psi.ArgumentList.Add(prNumber.ToString());
        psi.ArgumentList.Add("--source"); psi.ArgumentList.Add("/src");
        psi.ArgumentList.Add("--coverage");
        psi.ArgumentList.Add("--comment");
        psi.ArgumentList.Add("--owner"); psi.ArgumentList.Add(config.Repository.Owner);
        psi.ArgumentList.Add("--repo"); psi.ArgumentList.Add(config.Repository.Name);

        try
        {
            _process = SysProcess.Start(psi);
            logger.LogInformation("[ci check] Launched ci test for PR #{Pr} (image={Image}, pid={Pid}).",
                prNumber, GhcrToolImage.Latest, _process?.Id);
        }
        catch (Exception ex)
        {
            _process = null;
            logger.LogWarning(ex, "[ci check] Failed to launch ci test for PR #{Pr}.", prNumber);
        }
    }
}
