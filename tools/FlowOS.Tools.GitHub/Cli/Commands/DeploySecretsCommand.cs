using FlowOS.Tools.GitHub.Deploy;

namespace FlowOS.Tools.GitHub.Cli.Commands;

/// <summary>
/// Manage tool-owned deploy secrets (SOPS + age) stored encrypted-in-repo at
/// <c>secrets/&lt;env&gt;.sops.env</c>. Decryption at deploy time is wired into <c>deploy run</c>;
/// this group is for editing and validating the encrypted files. Secret VALUES are never printed.
/// Usage:
///   flowos-github deploy secrets validate --env &lt;env&gt;   (decrypt + list key names; no values)
///   flowos-github deploy secrets edit     --env &lt;env&gt;   (open the encrypted file in $EDITOR via sops)
/// </summary>
internal static class DeploySecretsCommand
{
    public static int Execute(string[] args)
    {
        var sub = args.Length > 2 ? args[2].ToLowerInvariant() : null;
        var target = DeployTarget.Resolve(CommandHelper.GetOption(args, "--env"));
        if (target is null)
        {
            Console.Error.WriteLine("deploy secrets failed: deploy.unknown_environment (use --env local|demo|staging|production)");
            return 1;
        }

        var file = SecretsManager.SecretsFile(target);
        return sub switch
        {
            "validate" => Validate(target, file),
            "edit" => Edit(file),
            _ => Unknown(),
        };
    }

    private static int Validate(DeployTarget target, string file)
    {
        if (!File.Exists(file))
        {
            Console.WriteLine($"environment: {target.Name}");
            Console.WriteLine($"secrets:     (none — {file} absent; host .env is the fallback)");
            return 0;
        }

        var result = new SecretsManager().Decrypt(target);
        if (result.IsFailure)
        {
            Console.Error.WriteLine($"deploy secrets validate failed: {string.Join("; ", result.Errors)}");
            return 1;
        }

        var keys = result.Value!.Keys.OrderBy(k => k, StringComparer.Ordinal).ToArray();
        Console.WriteLine($"environment: {target.Name}");
        Console.WriteLine($"file:        {file}");
        Console.WriteLine($"keys ({keys.Length}): {string.Join(", ", keys)}");
        if (keys.Length == 0)
        {
            Console.Error.WriteLine("deploy secrets validate: decrypted file has no keys");
            return 2;
        }

        return 0;
    }

    private static int Edit(string file)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(file)!);
        // sops opens the file in $EDITOR, decrypting for the session and re-encrypting on save using
        // the recipients from .sops.yaml. A new file is created encrypted on first save.
        var exit = DeployProcess.RunForward("sops", [file]);
        if (exit != 0)
            Console.Error.WriteLine($"deploy secrets edit failed: sops exit {exit} (is sops installed and .sops.yaml configured?)");
        return exit;
    }

    private static int Unknown()
    {
        Console.Error.WriteLine("Unknown subcommand. Try: deploy secrets validate --env <env> | deploy secrets edit --env <env>");
        return 1;
    }
}
