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
                ["podman", "compose", "-f", target.ComposeFile, "down"]),
        ]);

    public static DeployComposePlan BuildReset(DeployTarget target)
        => new(target,
        [
            new DeployRunStep(
                "down",
                $"tear down the {target.Name} stack AND drop its database volume (-v) — all local data is lost",
                ["podman", "compose", "-f", target.ComposeFile, "down", "-v"]),
            new DeployRunStep(
                "up",
                $"rebuild from source and bring the {target.Name} stack back up (fresh DB → migrate → reseed)",
                ["podman", "compose", "-f", target.ComposeFile, "up", "-d", "--build"]),
        ]);
}
