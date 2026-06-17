using FlowOS.Tools.GitHub.Common;

namespace FlowOS.Tools.GitHub.Deploy;

/// <summary>
/// Tool-managed deploy secrets (SOPS + age). Secrets live encrypted-in-repo at
/// <c>secrets/&lt;env&gt;.sops.env</c> (dotenv format — SOPS encrypts the values, leaves the keys
/// readable) and are decrypted by the tool at deploy time, then merged into the environment passed
/// to <c>podman compose up</c> so the compose <c>${VAR}</c> substitutions resolve. The age private
/// key lives only on the host (<c>SOPS_AGE_KEY_FILE</c>), never in the repo. Decryption is graceful:
/// an absent file yields an empty set so the host <c>.env</c> remains the fallback (no regression).
/// Parsing is pure and testable; the shell-out to <c>sops</c> is injected.
/// </summary>
public sealed class SecretsManager
{
    private readonly Func<string, bool> _fileExists;
    private readonly Func<string, (int ExitCode, string StdOut)> _decrypt;

    public SecretsManager()
        : this(File.Exists, path => DeployProcess.RunCapture("sops", ["-d", path])) { }

    public SecretsManager(Func<string, bool> fileExists, Func<string, (int ExitCode, string StdOut)> decrypt)
    {
        _fileExists = fileExists;
        _decrypt = decrypt;
    }

    /// <summary>The encrypted secrets file for an environment, relative to the repo root.</summary>
    public static string SecretsFile(DeployTarget target) => Path.Combine("secrets", $"{target.Name}.sops.env");

    /// <summary>
    /// Decrypts the environment's secrets file into a key→value map. Returns an empty map (success)
    /// when the file is absent — the host <c>.env</c> stays the source of truth in that case.
    /// </summary>
    public Result<IReadOnlyDictionary<string, string>> Decrypt(DeployTarget target)
    {
        var path = SecretsFile(target);
        if (!_fileExists(path))
            return Result<IReadOnlyDictionary<string, string>>.Success(Empty);

        var (exit, stdout) = _decrypt(path);
        if (exit != 0)
            return Result<IReadOnlyDictionary<string, string>>.Failure(
                $"deploy.secrets_decrypt_failed ({path} — sops exit {exit}; is SOPS_AGE_KEY_FILE set on the host?)");

        return Result<IReadOnlyDictionary<string, string>>.Success(ParseDotenv(stdout));
    }

    private static readonly IReadOnlyDictionary<string, string> Empty =
        new Dictionary<string, string>();

    /// <summary>
    /// Parses dotenv content: <c>KEY=VALUE</c> per line, ignoring blank lines and <c>#</c> comments,
    /// tolerating a leading <c>export</c>, splitting on the first <c>=</c>, and stripping a single pair
    /// of surrounding single/double quotes from the value. Pure — the unit of test for this manager.
    /// </summary>
    public static IReadOnlyDictionary<string, string> ParseDotenv(string content)
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var rawLine in content.Split('\n'))
        {
            var line = rawLine.Trim();
            if (line.Length == 0 || line[0] == '#')
                continue;

            if (line.StartsWith("export ", StringComparison.Ordinal))
                line = line["export ".Length..].TrimStart();

            var eq = line.IndexOf('=');
            if (eq <= 0)
                continue;

            var key = line[..eq].Trim();
            if (key.Length == 0)
                continue;

            var value = line[(eq + 1)..].Trim();
            if (value.Length >= 2
                && ((value[0] == '"' && value[^1] == '"') || (value[0] == '\'' && value[^1] == '\'')))
                value = value[1..^1];

            map[key] = value;
        }

        return map;
    }
}
