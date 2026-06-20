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
        // On Windows, docker-compose requires the buildx plugin to build images, which Podman does
        // not expose via the Docker API pipe. Split into two steps: use `podman build` directly
        // (no SSH preflight, just the OCI builder), then docker-compose up -d (no --build needed).
        var upSteps = UseDockerCompose
            ? new[]
            {
                new DeployRunStep(
                    "build",
                    $"build the {target.Name} web image via Podman (avoids docker-compose buildx requirement)",
                    BuildArgs(target)),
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

    // Podman can build OCI images natively without buildx. We tag the image to match the
    // DefaultImageTag so docker-compose up -d (without --build) picks it up from local storage.
    private static string[] BuildArgs(DeployTarget target) =>
        ["podman", "build", "-t", target.DefaultImageTag, "-f", "Containerfile", "."];
}
