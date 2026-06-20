using FlowOS.Tools.GitHub.Common;

namespace FlowOS.Tools.GitHub.Deploy;

/// <summary>
/// The local compose lifecycle behind <c>flowos-github deploy down</c> and <c>deploy reset</c>. The tool
/// owns run/deploy orchestration (ADR-0008: deployment is tool-driven; PowerShell holds no process logic).
/// Planning is pure; only the real run shells out via <see cref="DeployProcess"/>. <c>reset</c> drops the
/// database volume, so it is refused for the registry-backed environments (staging/production).
/// </summary>
public sealed class DeployComposeOperation
{
    public Result<DeployComposeOutcome> Down(string? env, bool dryRun)
    {
        var target = Resolve(env);
        if (target is null)
            return UnknownEnv();

        var plan = DeployComposePlan.BuildDown(target);
        if (dryRun)
            return Result<DeployComposeOutcome>.Success(new DeployComposeOutcome(target, plan, Executed: false, ExitCode: 0));

        var exit = Execute(plan, applyMigrations: false);
        return exit == 0
            ? Result<DeployComposeOutcome>.Success(new DeployComposeOutcome(target, plan, Executed: true, ExitCode: 0))
            : Result<DeployComposeOutcome>.Failure($"deploy.down_failed (podman compose down exit {exit})");
    }

    public Result<DeployComposeOutcome> Reset(string? env, bool dryRun)
    {
        var target = Resolve(env);
        if (target is null)
            return UnknownEnv();

        // reset runs `down -v`, which destroys the database volume. Only build-from-source envs
        // (local/demo) may be reset; refuse the registry-backed environments outright.
        if (!target.BuildsFromSource)
            return Result<DeployComposeOutcome>.Failure(
                "deploy.reset_refused_for_registry_env (down -v destroys the database volume; refused for staging/production)");

        var plan = DeployComposePlan.BuildReset(target);
        if (dryRun)
            return Result<DeployComposeOutcome>.Success(new DeployComposeOutcome(target, plan, Executed: false, ExitCode: 0));

        var exit = Execute(plan, applyMigrations: true);
        return exit == 0
            ? Result<DeployComposeOutcome>.Success(new DeployComposeOutcome(target, plan, Executed: true, ExitCode: 0))
            : Result<DeployComposeOutcome>.Failure($"deploy.reset_failed (podman compose exit {exit})");
    }

    private static DeployTarget? Resolve(string? env) => DeployTarget.Resolve(env);

    private static Result<DeployComposeOutcome> UnknownEnv()
        => Result<DeployComposeOutcome>.Failure("deploy.unknown_environment (use --env local|demo|staging|production)");

    private static int Execute(DeployComposePlan plan, bool applyMigrations)
    {
        foreach (var step in plan.Steps)
        {
            Console.WriteLine($"  [{step.Name}] {step.Description}");
            var env = BuildEnv(plan, step, applyMigrations);
            var exit = DeployProcess.RunForward(step.Command[0], step.Command.Skip(1).ToList(), env);
            if (exit != 0)
            {
                Console.Error.WriteLine($"  [{step.Name}] failed with exit code {exit}");
                return exit;
            }
            Console.WriteLine($"  [{step.Name}] done.");
        }

        return 0;
    }

    private static Dictionary<string, string>? BuildEnv(DeployComposePlan plan, DeployRunStep step, bool applyMigrations)
    {
        var env = new Dictionary<string, string>();

        // On Windows docker-compose reads DOCKER_HOST to find the daemon.
        // Podman exposes Docker API via this named pipe immediately after machine start,
        // whereas SSH (used by podman compose / podman build) can take 60+ s to become available.
        if (DeployComposePlan.UseDockerCompose)
        {
            env["DOCKER_HOST"] = "npipe:////./pipe/docker_engine";

            // The build step uses `docker-compose build`. Force the legacy built-in builder so
            // the missing buildx plugin is not required (buildx is only needed for multi-platform).
            if (step.Name == "build")
                env["COMPOSE_DOCKER_CLI_BUILD"] = "0";
        }

        // The reset `up` rebuilds and migrates on web start (compose.yaml does not set this itself).
        if (applyMigrations && step.Name == "up")
            env["FLOWOS_APPLY_MIGRATIONS"] = "true";

        return env.Count > 0 ? env : null;
    }
}
