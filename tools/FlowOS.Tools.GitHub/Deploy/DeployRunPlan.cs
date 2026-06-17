namespace FlowOS.Tools.GitHub.Deploy;

/// <summary>
/// The ordered steps a deploy run performs: pull the image from GHCR (the host never builds),
/// pre-migration backup, bring-up (image ref + migrations applied on start), health verification,
/// and release record. Pure and testable — the operation executes these; <c>--dry-run</c> prints them.
/// </summary>
public sealed record DeployRunPlan(DeployTarget Target, string ImageTag, string BackupPath, IReadOnlyList<DeployRunStep> Steps)
{
    public static DeployRunPlan Build(DeployTarget target, string imageTag, string backupPath, bool skipBackup)
    {
        var steps = new List<DeployRunStep>();

        // Registry-backed envs (staging/production) pull the image; local builds via compose.yaml.
        if (target.PullsFromRegistry)
            steps.Add(new DeployRunStep(
                "pull",
                $"pull {imageTag} from GHCR — the host never builds (ADR-0008 §3/§4)",
                ["podman", "pull", imageTag]));

        if (!skipBackup)
        {
            steps.Add(new DeployRunStep(
                "backup",
                $"pg_dump the running database to {backupPath} before migrating (upload to R2 if configured)",
                ["podman", "compose", "-f", target.ComposeFile, "exec", "-T", "db",
                 "pg_dump", "-U", "${POSTGRES_USER:-flowos}", "-d", "${POSTGRES_DB:-flowos}"]));
        }

        steps.Add(new DeployRunStep(
            "secrets",
            $"decrypt secrets/{target.Name}.sops.env via SOPS and inject into the compose environment "
                + "(skipped when the file is absent — the host .env is the fallback)",
            ["sops", "-d", $"secrets/{target.Name}.sops.env"]));

        // Build-from-source envs (local/demo) rebuild the image on up; registry-backed envs run the pulled image.
        string[] upCommand = target.BuildsFromSource
            ? ["podman", "compose", "-f", target.ComposeFile, "up", "-d", "--build"]
            : ["podman", "compose", "-f", target.ComposeFile, "up", "-d"];
        steps.Add(new DeployRunStep(
            "deploy",
            $"bring up the stack on {ImageTagDisplay(imageTag)} (registry envs pin the up to the pulled "
                + "image's digest so the app container actually recreates — #1145); migrations are "
                + "applied on web start (FLOWOS_APPLY_MIGRATIONS=true)",
            upCommand));

        steps.Add(new DeployRunStep(
            "health",
            $"poll {target.HealthUrl} until ready (abort the deploy if it never becomes healthy)",
            ["curl", "-fsS", target.HealthUrl]));

        steps.Add(new DeployRunStep(
            "record",
            "write the release record (sha, version, image tag, backup, rollback pointer)",
            ["flowos-github", "deploy", "record"]));

        return new DeployRunPlan(target, imageTag, backupPath, steps);
    }

    private static string ImageTagDisplay(string tag) => tag;
}
