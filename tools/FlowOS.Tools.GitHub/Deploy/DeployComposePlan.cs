using System.Runtime.InteropServices;

namespace FlowOS.Tools.GitHub.Deploy;

/// <summary>
/// The ordered steps for a compose-lifecycle command (<c>deploy down</c> / <c>deploy reset</c>).
/// Pure and testable — the operation executes these; <c>--dry-run</c> prints them. Reuses
/// <see cref="DeployRunStep"/> for the label + command shape.
/// </summary>
public sealed record DeployComposePlan(DeployTarget Target, IReadOnlyList<DeployRunStep> Steps)
{
    public static DeployComposePlan BuildDown(DeployTarget target)
        => new(target,
        [
            new DeployRunStep(
                "down",
                $"stop the {target.Name} stack and remove its containers and network (the database volume is kept)",
                [..Compose(target), "down"]),
        ]);

    public static DeployComposePlan BuildReset(DeployTarget target)
    {
        // On Windows, `podman build` and `podman compose` both SSH into the Podman VM — the same
        // preflight that fails after machine start. Use `docker-compose build` instead: it goes
        // through the Docker API named pipe (no SSH), and COMPOSE_DOCKER_CLI_BUILD=0 in BuildEnv
        // forces the legacy built-in builder so the missing buildx plugin is not required.
        var upSteps = UseDockerCompose
            ? new[]
            {
                new DeployRunStep(
                    "build",
                    $"build the {target.Name} web image via docker-compose (Docker API pipe, legacy builder)",
                    [..Compose(target), "build"]),
                new DeployRunStep(
                    "up",
                    $"bring the {target.Name} stack up (image already built — no --build flag)",
                    [..Compose(target), "up", "-d"]),
            }
            : new[]
            {
                new DeployRunStep(
                    "up",
                    $"rebuild from source and bring the {target.Name} stack back up (fresh DB → migrate → reseed)",
                    [..Compose(target), "up", "-d", "--build"]),
            };

        return new(target,
        [
            new DeployRunStep(
                "down",
                $"tear down the {target.Name} stack AND drop its database volume (-v) — all local data is lost",
                [..Compose(target), "down", "-v"]),
            ..upSteps,
        ]);
    }

    // On Windows, use docker-compose directly with the Docker API named pipe — bypasses
    // podman compose's SSH preflight which fails for ~60 s after podman machine start.
    // docker-compose.exe ships with Podman on Windows (via WindowsApps) and uses Docker API,
    // which Podman exposes via \\.\pipe\docker_engine immediately after machine start.
    internal static bool UseDockerCompose => RuntimeInformation.IsOSPlatform(OSPlatform.Windows);

    private static string[] Compose(DeployTarget target) =>
        UseDockerCompose
            ? ["docker-compose", "-f", target.ComposeFile]
            : ["podman", "compose", "-f", target.ComposeFile];

}
